import { readFileSync, readdirSync } from 'node:fs'
import { parse } from '@vue/compiler-sfc'
import { NodeTypes } from '@vue/compiler-dom'
import ts from 'typescript'

function readMessages(value, locale, prefix = '') {
  return Object.entries(value).flatMap(([key, child]) => {
    const path = prefix ? `${prefix}.${key}` : key
    // Status codes and HTTP error codes are also used as message keys.
    if (/^k\d+$/.test(key) || !/^[A-Za-z0-9]+(?:[._-][A-Za-z0-9]+)*$/.test(key)) {
      throw new Error(`${locale}: invalid message key "${path}"`)
    }
    if (child && typeof child === 'object' && !Array.isArray(child)) {
      return readMessages(child, locale, path)
    }
    if (typeof child !== 'string' || !child.trim()) {
      throw new Error(`${locale}: expected a non-empty message for "${path}"`)
    }
    return [[path, child]]
  })
}

function catalog(messages, locale) {
  const entries = readMessages(messages, locale)
  const result = new Map(entries)
  if (result.size !== entries.length) throw new Error(`${locale}: duplicate message paths`)
  for (const [key, value] of result) {
    if (value.includes('.') && result.has(value)) {
      throw new Error(`${locale}: "${key}" uses a message key as its translation`)
    }
  }
  return result
}

const messagesDirectory = new URL('../src/i18n/messages/', import.meta.url)
const catalogs = new Map()
for (const index of readdirSync(messagesDirectory).filter(name => name.endsWith('.ts')).sort()) {
  const locale = index.slice(0, -'.ts'.length)
  const messages = (await import(new URL(index, messagesDirectory))).default
  const moduleKeys = new Set()
  const localeDirectory = new URL(`${locale}/`, messagesDirectory)
  for (const file of readdirSync(localeDirectory).filter(name => name.endsWith('.ts'))) {
    const module = (await import(new URL(file, localeDirectory))).default
    for (const key of Object.keys(module)) {
      if (moduleKeys.has(key)) throw new Error(`${locale}: duplicate message group "${key}" in ${file}`)
      moduleKeys.add(key)
    }
  }
  for (const key of moduleKeys) {
    if (!Object.hasOwn(messages, key)) throw new Error(`${locale}: message group "${key}" is missing from ${index}`)
  }
  catalogs.set(locale, catalog(messages, locale))
}
const reference = catalogs.get('zh-CN')
if (!reference) throw new Error('Missing the default zh-CN catalog.')

const sourceDirectory = new URL('../src/', import.meta.url)
const hardcoded = []
const missingReferences = []
const displayAttributes = /^(?:title|label|placeholder|aria-label|alt|empty-text|active-text|inactive-text|start-placeholder|end-placeholder)$/
const writtenText = /\p{Script=Han}|\p{L}{2}/u
const expressionParts = new Set([
  ts.SyntaxKind.PlusToken,
  ts.SyntaxKind.QuestionQuestionToken,
  ts.SyntaxKind.BarBarToken,
])

function checkExpression(expression, name, line) {
  const tree = ts.createSourceFile('template.ts', `(${expression})`, ts.ScriptTarget.Latest, true)
  const statement = tree.statements[0]
  if (!statement || !ts.isExpressionStatement(statement)) return

  function inspect(node) {
    if (ts.isParenthesizedExpression(node)) {
      inspect(node.expression)
    } else if (ts.isConditionalExpression(node)) {
      inspect(node.whenTrue)
      inspect(node.whenFalse)
    } else if (ts.isBinaryExpression(node) && expressionParts.has(node.operatorToken.kind)) {
      inspect(node.left)
      inspect(node.right)
    } else if (ts.isStringLiteralLike(node) && writtenText.test(node.text)) {
      hardcoded.push(`${name}:${line}: ${node.text}`)
    } else if (ts.isTemplateExpression(node)) {
      const parts = [node.head.text, ...node.templateSpans.map(span => span.literal.text)]
      if (parts.some(part => writtenText.test(part))) hardcoded.push(`${name}:${line}: ${expression}`)
    }
  }
  inspect(statement.expression)
}

function checkTemplate(node, name) {
  if (node.type === NodeTypes.TEXT && writtenText.test(node.content)) {
    hardcoded.push(`${name}:${node.loc.start.line}: ${node.content.trim()}`)
  }
  if (node.type === NodeTypes.ELEMENT) {
    for (const attr of node.props) {
      if (attr.type === NodeTypes.ATTRIBUTE && displayAttributes.test(attr.name) && writtenText.test(attr.value?.content ?? '')) {
        hardcoded.push(`${name}:${attr.loc.start.line}: ${attr.name}="${attr.value.content}"`)
      }
      if (attr.type === NodeTypes.DIRECTIVE && attr.name === 'bind' && attr.exp
        && attr.arg?.isStatic && displayAttributes.test(attr.arg.content)) {
        checkExpression(attr.exp.content, name, attr.loc.start.line)
      }
    }
  }
  if (node.type === NodeTypes.INTERPOLATION) {
    checkExpression(node.content.content, name, node.loc.start.line)
  }
  for (const child of node.children ?? []) checkTemplate(child, name)
}

for (const name of readdirSync(sourceDirectory, { recursive: true }).filter((file) =>
  /\.(?:vue|ts)$/.test(file) && !/^i18n[/\\]messages[/\\]/.test(file))) {
  const source = readFileSync(new URL(name.replaceAll('\\', '/'), sourceDirectory), 'utf8')
  if (name.endsWith('.vue')) {
    const { descriptor, errors } = parse(source, { filename: name })
    if (errors.length) throw new Error(`${name}: ${errors.join(', ')}`)
    if (descriptor.template?.ast) checkTemplate(descriptor.template.ast, name)
  }
  for (const match of source.matchAll(/(?<![\w.])(?:\$?t|translate)\(\s*(['"])([^'"\r\n]+)\1/g)) {
    if (!reference.has(match[2])) missingReferences.push(`${name}: ${match[2]}`)
  }
}

const placeholders = (value) => [...new Set([...value.matchAll(/\{(\w+)\}/g)].map((match) => match[1]))].sort().join(',')
const catalogErrors = []
for (const [locale, candidate] of catalogs) {
  if (candidate === reference) continue
  for (const [key, value] of reference) {
    if (!candidate.has(key)) catalogErrors.push(`${locale}: missing "${key}"`)
    else if (placeholders(value) !== placeholders(candidate.get(key))) {
      catalogErrors.push(`${locale}: interpolation parameters differ for "${key}"`)
    }
  }
  for (const key of candidate.keys()) {
    if (!reference.has(key)) catalogErrors.push(`${locale}: extra "${key}"`)
  }
}

if (catalogErrors.length || hardcoded.length || missingReferences.length) {
  if (catalogErrors.length) console.error(catalogErrors.join('\n'))
  if (hardcoded.length) console.error(`Hardcoded text in Vue templates:\n${hardcoded.join('\n')}`)
  if (missingReferences.length) console.error(`Missing translations referenced by source:\n${missingReferences.join('\n')}`)
  process.exitCode = 1
} else {
  console.log(`i18n catalogs match (${catalogs.size} locales, ${reference.size} keys each).`)
}
