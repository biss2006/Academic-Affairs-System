import { globSync, readFileSync } from 'node:fs'
import { posix } from 'node:path'
import { parse } from '@vue/compiler-sfc'
import ts from 'typescript'

function checkReference(file, specifier, lazy, typeOnly) {
  const path = specifier.replaceAll('\\', '/').split(/[?#]/, 1)[0]
  let target
  if (path.startsWith('.')) target = posix.join('/src', posix.dirname(file), path)
  else if (path.startsWith('/src/')) target = posix.normalize(path)
  else return

  const source = file.toLowerCase().split('/')
  const [, root, directory, module, layer] = target.toLowerCase().split('/')
  if (root !== 'src') return
  if (source[0] === 'modules' && directory === 'views') return 'module imports a legacy page'
  if (directory === 'views' && target.toLowerCase().endsWith('.vue') && source[0] !== 'views'
      && !(file === 'router/index.ts' && lazy)) return 'shared code cannot depend on legacy pages'
  if (directory !== 'modules') return
  if (source[0] === 'modules' && source[1] === module) {
    if (['api', 'types'].includes(source[2]) && ['components', 'composables'].includes(layer)) {
      if (source[2] === 'types' && layer === 'composables' && typeOnly) return
      return 'module data layer depends on UI or runtime composables'
    }
    if (layer === 'views' && target.toLowerCase().endsWith('.vue')) return 'module views are router entry points'
    return
  }
  if (file === 'router/index.ts' && layer === 'views' && lazy && target.endsWith('.vue') && path === specifier) return
  return source[0] === 'modules' ? 'direct dependency on another module' : 'only the router may lazy-load module views'
}

export function checkSource(file, source) {
  const errors = []
  function check(specifier, line, lazy = false, typeOnly = false) {
    const reason = checkReference(file, specifier, lazy, typeOnly)
    if (reason) errors.push(`${file}:${line}: ${reason} (${specifier})`)
  }

  function script(text, startLine) {
    const tree = ts.createSourceFile(file.endsWith('.vue') ? file + '.ts' : file, text, ts.ScriptTarget.Latest, true)
    function visit(node) {
      let literal
      let lazy = false
      if (ts.isImportDeclaration(node) || ts.isExportDeclaration(node)) literal = node.moduleSpecifier
      else if (ts.isImportTypeNode(node) && ts.isLiteralTypeNode(node.argument)) literal = node.argument.literal
      else if (ts.isExternalModuleReference(node)) literal = node.expression
      else if (ts.isCallExpression(node)) {
        lazy = node.expression.kind === ts.SyntaxKind.ImportKeyword
        if (lazy || (ts.isIdentifier(node.expression) && node.expression.text === 'require')) literal = node.arguments[0]
      }
      if (literal && ts.isStringLiteralLike(literal)) {
        const typeOnly = ts.isImportTypeNode(node)
          || (ts.isImportDeclaration(node) && node.importClause?.isTypeOnly)
          || (ts.isExportDeclaration(node) && node.isTypeOnly)
        check(literal.text, startLine + tree.getLineAndCharacterOfPosition(literal.getStart(tree)).line, lazy, typeOnly)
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

if (import.meta.main) {
  const cwd = new URL('../src/', import.meta.url)
  const files = globSync('**/*.{vue,ts,tsx,js,jsx,mjs,mts}', { cwd })
    .map(path => path.replaceAll('\\', '/')).sort()
  if (!files.some(file => file.startsWith('modules/'))) throw new Error('No frontend modules found')
  const errors = files.flatMap(file => checkSource(file, readFileSync(new URL(file, cwd), 'utf8')))
  if (errors.length) {
    console.error(errors.join('\n'))
    process.exitCode = 1
  } else console.log(`Module boundaries checked in ${files.length} source files.`)
}
