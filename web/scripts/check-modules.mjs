import { existsSync, globSync, readFileSync } from 'node:fs'
import { posix } from 'node:path'
import { parse } from '@vue/compiler-sfc'
import ts from 'typescript'

const routeEntries = new Set([
  'router/index.ts', 'router/workspaceRoutes.ts', 'router/teachingRoutes.ts', 'router/campusRoutes.ts',
  'router/assessmentRoutes.ts', 'router/studentAffairsRoutes.ts', 'router/administrationRoutes.ts',
])

function checkReference(file, specifier, lazy, typeOnly, onDependency) {
  const path = specifier.replaceAll('\\', '/').split(/[?#]/, 1)[0]
  let target
  if (path.startsWith('.')) target = posix.join('/src', posix.dirname(file), path)
  else if (path.startsWith('/')) target = posix.normalize(path)
  else return

  const source = file.toLowerCase().split('/')
  const [, root, directory, module, layer] = target.toLowerCase().split('/')
  if (root !== 'src') return
  if (!typeOnly) onDependency?.(target.slice('/src/'.length))
  if (directory === 'views') return 'legacy page imports are forbidden'
  if (source[0] === 'modules' && ['api', 'types'].includes(source[2])) {
    if (['components', 'composables'].includes(directory) || target.toLowerCase().endsWith('.vue')) {
      return 'module data layer depends on UI or shared composables'
    }
    if (source[2] === 'types' && !typeOnly) return 'module types require type-only imports'
  }
  if (directory !== 'modules') return
  if (source[0] === 'modules' && source[1] === module) {
    if (['api', 'types'].includes(source[2]) && ['components', 'composables'].includes(layer)) {
      if (source[2] === 'types' && layer === 'composables' && typeOnly) return
      return 'module data layer depends on UI or runtime composables'
    }
    if (layer === 'views' && target.toLowerCase().endsWith('.vue')) return 'module views are router entry points'
    return
  }
  if (routeEntries.has(file) && layer === 'views' && lazy && target.endsWith('.vue') && path === specifier) return
  return source[0] === 'modules' ? 'direct dependency on another module' : 'only the router may lazy-load module views'
}

function isGlobCall(expression) {
  return ts.isPropertyAccessExpression(expression) && expression.name.text === 'glob'
    && ts.isMetaProperty(expression.expression)
    && expression.expression.keywordToken === ts.SyntaxKind.ImportKeyword
    && expression.expression.name.text === 'meta'
}

export function checkSource(file, source, files = [], onDependency) {
  if (file.toLowerCase().startsWith('views/')) return [`${file}: move legacy source into a business module`]
  const errors = []
  function check(specifier, line, lazy = false, typeOnly = false) {
    const reason = checkReference(file, specifier, lazy, typeOnly, onDependency)
    if (reason) errors.push(`${file}:${line}: ${reason} (${specifier})`)
  }

  function checkGlob(argument, line) {
    const patterns = argument && ts.isArrayLiteralExpression(argument) ? argument.elements : [argument]
    const include = []
    const exclude = []
    for (const pattern of patterns) {
      if (!pattern || !ts.isStringLiteralLike(pattern) || !/^!?(?:\.{1,2}\/|\/)/.test(pattern.text)) {
        errors.push(`${file}:${line}: glob requires literal relative or absolute paths`)
        return
      }
      const negative = pattern.text.startsWith('!')
      const path = negative ? pattern.text.slice(1) : pattern.text
      const resolved = posix.resolve('/src', posix.dirname(file), path)
      if (negative) exclude.push(resolved)
      else include.push(resolved)
    }
    for (const candidate of files) {
      const path = '/src/' + candidate
      if (include.some(pattern => posix.matchesGlob(path, pattern))
          && !exclude.some(pattern => posix.matchesGlob(path, pattern))) check(path, line)
    }
  }

  function script(text, startLine) {
    const tree = ts.createSourceFile(file.endsWith('.vue') ? file + '.ts' : file, text, ts.ScriptTarget.Latest, true)
    const lineOf = node => startLine + tree.getLineAndCharacterOfPosition(node.getStart(tree)).line
    function visit(node) {
      let literal
      let lazy = false
      if (ts.isImportDeclaration(node) || ts.isExportDeclaration(node)) literal = node.moduleSpecifier
      else if (ts.isImportTypeNode(node) && ts.isLiteralTypeNode(node.argument)) literal = node.argument.literal
      else if (ts.isExternalModuleReference(node)) literal = node.expression
      else if (ts.isCallExpression(node)) {
        lazy = node.expression.kind === ts.SyntaxKind.ImportKeyword
        if (isGlobCall(node.expression)) checkGlob(node.arguments[0], lineOf(node))
        if (lazy || (ts.isIdentifier(node.expression) && node.expression.text === 'require')) {
          literal = node.arguments[0]
          if (!literal || !ts.isStringLiteralLike(literal)) {
            errors.push(`${file}:${lineOf(node)}: dynamic dependency requires a literal path`)
          }
        }
      }
      if (literal && ts.isStringLiteralLike(literal)) {
        const bindings = ts.isImportDeclaration(node) && !node.importClause?.name
          ? node.importClause?.namedBindings : ts.isExportDeclaration(node) ? node.exportClause : undefined
        const typeOnly = ts.isImportTypeNode(node)
          || (bindings && (ts.isNamedImports(bindings) || ts.isNamedExports(bindings))
            && bindings.elements.length > 0 && bindings.elements.every(item => item.isTypeOnly))
          || (ts.isImportDeclaration(node) && node.importClause?.isTypeOnly)
          || (ts.isExportDeclaration(node) && node.isTypeOnly)
        check(literal.text, lineOf(literal), lazy, typeOnly)
      }
      ts.forEachChild(node, visit)
    }
    visit(tree)
  }

  if (file.endsWith('.vue')) {
    const result = parse(source, { filename: file })
    if (result.errors.length) throw new Error(`${file}: ${result.errors.join(', ')}`)
    const { script: regular, scriptSetup, template, styles } = result.descriptor
    const blocks = [regular, scriptSetup, template, ...styles].filter(Boolean)
    for (const block of blocks.sort((a, b) => a.loc.start.offset - b.loc.start.offset)) {
      if (block.src) check(block.src, block.loc.start.line)
      if (block.type === 'script') script(block.content, block.loc.start.line)
    }
  } else script(source, 1)
  return errors
}

export function checkProject(files, read) {
  const known = new Set(files)
  const graph = new Map()
  const errors = []
  for (const file of files) {
    const dependencies = new Set()
    graph.set(file, dependencies)
    const source = read(file)
    if (!file.startsWith('i18n/') && !file.endsWith('.d.ts')) warnIfLarge(file, source)
    errors.push(...checkSource(file, source, files, path => {
      const target = [path, path + '.ts', path + '.js', path + '.vue', path + '/index.ts', path + '/index.js']
        .find(candidate => known.has(candidate))
      if (target) dependencies.add(target)
    }))
  }
  const completed = new Set()
  const stack = []
  function visit(file) {
    if (completed.has(file)) return
    const start = stack.indexOf(file)
    if (start !== -1) {
      errors.push('Dependency cycle: ' + [...stack.slice(start), file].join(' -> '))
      return
    }
    stack.push(file)
    for (const dependency of graph.get(file)) visit(dependency)
    stack.pop()
    completed.add(file)
  }
  for (const file of files) visit(file)
  return errors
}

function warnIfLarge(file, source) {
  const count = source.replace(/\r?\n$/, '').split('\n').length
  if (count >= 500) console.warn('Large source file: ' + file + ' (' + count + ' lines)')
}

if (import.meta.main) {
  const cwd = new URL('../src/', import.meta.url)
  const files = globSync('**/*.{vue,ts,tsx,js,jsx,mjs,mts,cjs,cts}', { cwd })
    .map(path => path.replaceAll('\\', '/')).sort()
  if (!files.some(file => file.startsWith('modules/'))) throw new Error('No frontend modules found')
  const errors = checkProject(files, file => readFileSync(new URL(file, cwd), 'utf8'))
  // Standalone frontend builds may not include the API checkout.
  const api = new URL('../../src/Jiaowu.Api/', import.meta.url)
  if (existsSync(api)) {
    const exclude = ['bin/**', 'obj/**', '**/Migrations/**', '**/*.g.cs', '**/*.Designer.cs']
    for (const path of globSync('**/*.cs', { cwd: api, exclude })) {
      const file = path.replaceAll('\\', '/')
      warnIfLarge('Jiaowu.Api/' + file, readFileSync(new URL(file, api), 'utf8'))
    }
  }
  if (errors.length) {
    console.error(errors.join('\n'))
    process.exitCode = 1
  } else console.log(`Module boundaries checked in ${files.length} source files.`)
}
