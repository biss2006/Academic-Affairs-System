import {
  copyFileSync,
  existsSync,
  mkdirSync,
  readFileSync,
  readdirSync,
  writeFileSync,
} from 'node:fs'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createRequire } from 'node:module'

const webRoot = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const appsettingsPath = resolve(webRoot, '..', 'src', 'Jiaowu.Api', 'appsettings.json')
const branding = JSON.parse(readFileSync(appsettingsPath, 'utf8')).Branding

if (!branding?.BrandName?.trim() || !branding?.ShortName?.trim()) {
  throw new Error('appsettings.json 中缺少 Branding:BrandName 或 Branding:ShortName。')
}

function escapeXml(value) {
  return String(value)
    .replaceAll('&', '&amp;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;')
    .replaceAll("'", '&apos;')
}

function updateFile(path, update) {
  if (!existsSync(path)) return false
  const current = readFileSync(path, 'utf8')
  const next = update(current)
  if (next !== current) writeFileSync(path, next, 'utf8')
  return true
}

function copyTemplateTree(source, destination) {
  if (!existsSync(source)) {
    throw new Error(`缺少原生模板目录：${source}`)
  }
  mkdirSync(destination, { recursive: true })
  for (const entry of readdirSync(source, { withFileTypes: true })) {
    const sourcePath = resolve(source, entry.name)
    const destinationPath = resolve(destination, entry.name)
    if (entry.isDirectory()) copyTemplateTree(sourcePath, destinationPath)
    else copyFileSync(sourcePath, destinationPath)
  }
}

function configureAndroid() {
  const androidRoot = resolve(webRoot, 'android')
  const variablesPath = resolve(webRoot, 'android', 'variables.gradle')
  const templateRoot = resolve(webRoot, 'native', 'android')
  const manifestPath = resolve(
    androidRoot,
    'app',
    'src',
    'main',
    'AndroidManifest.xml',
  )
  if (!existsSync(variablesPath)) return false

  copyTemplateTree(templateRoot, androidRoot)
  if (!existsSync(manifestPath)) {
    throw new Error('Android 原生模板未生成 AndroidManifest.xml。')
  }

  updateFile(variablesPath, content => {
    if (!/minSdkVersion\s*=\s*\d+/.test(content)) {
      throw new Error('未在 android/variables.gradle 中找到 minSdkVersion。')
    }
    return content.replace(/minSdkVersion\s*=\s*\d+/, 'minSdkVersion = 26')
  })

  const resRoot = resolve(androidRoot, 'app', 'src', 'main', 'res')
  for (const directory of readdirSync(resRoot).filter(name => /^values(?:-|$)/.test(name))) {
    updateFile(resolve(resRoot, directory, 'strings.xml'), content => content
      .replaceAll('{{BRAND_NAME}}', escapeXml(branding.BrandName.trim()))
      .replaceAll('{{SHORT_NAME}}', escapeXml(branding.ShortName.trim())))
  }

  updateFile(manifestPath, content => {
    const declarations = [
      '<uses-permission android:name="android.permission.CAMERA" />',
      '<uses-permission android:name="android.permission.ACCESS_COARSE_LOCATION" />',
      '<uses-permission android:name="android.permission.ACCESS_FINE_LOCATION" />',
      '<uses-feature android:name="android.hardware.camera" android:required="false" />',
      '<uses-feature android:name="android.hardware.location.gps" android:required="false" />',
    ]
    const missing = declarations.filter(declaration => !content.includes(declaration))
    if (!missing.length) return content
    return content.replace(
      '</manifest>',
      `    ${missing.join('\n    ')}\n</manifest>`,
    )
  })
  return true
}

function configureIos() {
  const iosProjectRoot = resolve(webRoot, 'ios', 'App')
  const appRoot = resolve(iosProjectRoot, 'App')
  const infoPlistPath = resolve(appRoot, 'Info.plist')
  if (!existsSync(infoPlistPath)) return false

  const resources = resolve(webRoot, 'native', 'ios')
  copyTemplateTree(resources, appRoot)

  const fileName = 'InfoPlist.strings'
  const localeDirectories = readdirSync(resources).filter(name => name.endsWith('.lproj'))
  const projectPath = resolve(iosProjectRoot, 'App.xcodeproj', 'project.pbxproj')
  const { project } = createRequire(import.meta.resolve('@capacitor/cli'))('xcode')
  const xcodeProject = project(projectPath).parseSync()
  const previousProject = xcodeProject.writeSync()
  let variantKey = xcodeProject.findPBXVariantGroupKey({ name: fileName })
  if (!variantKey) {
    const appGroup = xcodeProject.findPBXGroupKey({ path: 'App' })
    if (!appGroup) throw new Error('Could not find the App group in the iOS project.')
    variantKey = xcodeProject.pbxCreateVariantGroup(fileName)
    xcodeProject.addToPbxGroup({ fileRef: variantKey, basename: fileName }, appGroup)
    const buildFile = {
      uuid: xcodeProject.generateUuid(),
      fileRef: variantKey,
      basename: fileName,
      target: xcodeProject.getFirstTarget().uuid,
      group: 'Resources',
    }
    xcodeProject.addToPbxBuildFileSection(buildFile)
    xcodeProject.addToPbxResourcesBuildPhase(buildFile)
  }
  const variant = xcodeProject.getPBXVariantGroupByKey(variantKey)
  for (const dir of localeDirectories) {
    const locale = dir.slice(0, -'.lproj'.length)
    const file = xcodeProject.addFile(`${dir}/${fileName}`, variantKey)
    if (file) {
      const references = xcodeProject.pbxFileReferenceSection()
      references[file.fileRef].name = JSON.stringify(locale)
      delete references[file.fileRef].explicitFileType
      references[`${file.fileRef}_comment`] = locale
      variant.children.find(child => child.value === file.fileRef).comment = locale
    }
    xcodeProject.addKnownRegion(locale)
  }
  const configuredProject = xcodeProject.writeSync()
  if (configuredProject !== previousProject) writeFileSync(projectPath, configuredProject, 'utf8')

  const english = readFileSync(resolve(resources, 'en.lproj', fileName), 'utf8')
  const descriptions = [...english.matchAll(/^"([^"]+)"\s*=\s*("(?:[^"\\]|\\.)*");$/gm)]
    .map(([, key, value]) => [key, JSON.parse(value)])
  updateFile(infoPlistPath, content => {
    const missing = descriptions.filter(([key]) => !content.includes(`<key>${key}</key>`))
    if (!missing.length) return content
    const entries = missing
      .map(([key, value]) => `\t<key>${key}</key>\n\t<string>${escapeXml(value)}</string>`)
      .join('\n')
    return content.replace('</dict>', `${entries}\n</dict>`)
  })
  return true
}

const configuredPlatforms = [
  configureAndroid() ? 'Android' : null,
  configureIos() ? 'iOS' : null,
].filter(Boolean)

if (!configuredPlatforms.length) {
  throw new Error('尚未生成 Capacitor 原生工程，请先运行 pnpm exec cap add android 或 ios。')
}

console.log(`已配置 ${configuredPlatforms.join('、')} 的扫码、定位和原生桌面体验。`)
