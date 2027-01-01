import { test } from 'node:test'
import assert from 'node:assert/strict'
import { checkProject, checkSource } from './check-modules.mjs'

test('router loads views lazily, modules use local and shared code', () => {
  assert.deepEqual(checkSource('router/index.ts', "const view = () => import('../modules/grades/views/GradesView.vue')"), [])
  assert.deepEqual(checkSource('modules/grades/views/GradesView.vue', `
    <script setup lang="ts">
    import http from '../../../api/http'
    import { local } from '../api/sheets'
    // import ignored from '../../experiments/api'
    </script>
    <style scoped src="../styles.css"></style>`), [])
})

test('type imports, re-exports, dynamic imports and Vue sources cannot cross modules', () => {
  const issues = checkSource('modules/grades/views/A.vue', `<script setup lang="ts">
import type { A } from '../../experiments/types'
export { B } from '/src/modules/experiments/api'
type C = import('../../experiments/types').C
const panel = import('../../experiments/components/P.vue?raw')
</script>
<style src="../../experiments/panel.css"></style>`)
  assert.equal(issues.length, 5)
  assert.match(issues[0], /A.vue:2: direct dependency/)
})

test('shared code cannot depend on modules and routing does not expose internals', () => {
  for (const [file, source] of [
    ['components/Shared.ts', "import '../modules/grades/api'"],
    ['router/index.ts', "import '../modules/grades/views/GradesView.vue'"],
    ['router/index.ts', "import('../modules/grades/components/Grid.vue')"],
    ['modules/grades/api/data.ts', "import '../../../views/Legacy.vue'"],
  ]) assert.equal(checkSource(file, source).length, 1, file)
})

test('even local components and composables cannot import a page', () => {
  assert.deepEqual(checkSource('modules/personnel/views/PersonnelView.vue',
    '<template><main /></template><style scoped src="./registry.css"></style>'), [])
  for (const file of ['components/Grid.vue', 'composables/useGrid.ts']) {
    const code = "const page = import('../views/PersonnelView.vue')"
    const source = file.endsWith('.vue') ? `<script setup>${code}</script>` : code
    assert.match(checkSource('modules/personnel/' + file, source)[0], /router entry points/)
  }
})

test('data access is independent of UI and type-only contracts remain usable', () => {
  assert.deepEqual(checkSource('modules/teaching/api/tasks.ts', "import type { Task } from '../types/tasks'"), [])
  assert.equal(checkSource('modules/teaching/api/tasks.ts', "import '../components/Picker.vue'").length, 1)
  assert.deepEqual(checkSource('modules/grades/types/actions.ts', "import type { useReview } from '../composables/useReview'"), [])
  assert.equal(checkSource('modules/teaching/types/task.ts', "import '../composables/useTasks'").length, 1)
})

test('only the router entry loads Vue pages, without raw source or URL queries', () => {
  const view = '../modules/teaching/views/TeachingTasksView.vue'
  assert.equal(checkSource('router/helpers.ts', `import('${view}')`).length, 1)
  for (const query of ['?raw', '?url', '#fragment']) {
    assert.equal(checkSource('router/index.ts', `import('${view}${query}')`).length, 1)
  }
})

test('shared code cannot use legacy pages to bypass the router', () => {
  assert.equal(checkSource('api/load.ts', "import('../views/OldView.vue')").length, 1)
  assert.equal(checkSource('router/index.ts', "import('../views/OldView.vue')").length, 1)
})

test('unreferenced sources cannot restore the legacy views directory', () => {
  assert.equal(checkSource('views/OldView.vue', '<template />').length, 1)
  assert.equal(checkSource('Views/nested/useOld.ts', '').length, 1)
})

test('dynamic loaders must expose paths to the boundary checker', () => {
  for (const code of [
    'import(target)', 'require(target)', "import('../' + name)", 'import(`../${module}/api`)',
    'import.meta.glob(pattern)', "import('/other/../src/modules/grades/api/tasks')",
  ]) assert.equal(checkSource('modules/teaching/api/tasks.ts', code).length, 1, code)
  assert.deepEqual(checkSource('modules/teaching/views/A.ts', "import('../components/Editor.vue')"), [])
})

test('glob imports check matching files including page and module boundaries', () => {
  const files = ['modules/a/components/Form.vue', 'modules/a/views/Page.vue', 'modules/b/components/Card.vue']
  const file = 'modules/a/index.ts'
  assert.deepEqual(checkSource(file, "import.meta.glob('./components/*.vue')", files), [])
  assert.deepEqual(checkSource(file, "import.meta.glob(['./**/*.vue', '!./views/**'])", files), [])
  const issues = checkSource(file, "import.meta.glob('/src/modules/**/*.vue', { eager: true })", files)
  assert.equal(issues.length, 2)
  assert.match(issues[0], /router entry points/)
  assert.match(issues[1], /another module/)
  assert.equal(checkSource('router/index.ts', "import.meta.glob('../modules/*/views/*.vue')", files).length, 1)
})

test('shared UI cannot leak into module data layers and contracts have no runtime imports', () => {
  const api = 'modules/teaching/api/tasks.ts'
  const types = 'modules/teaching/types/task.ts'
  assert.equal(checkSource(api, "import '../../../components/Dialog.vue'").length, 1)
  assert.equal(checkSource(api, "import '../../../composables/useCursorPaging'").length, 1)
  assert.equal(checkSource(types, "import { load } from '../api/tasks'").length, 1)
  assert.equal(checkSource(types, "export { task } from '../../../utils/tasks'").length, 1)
  assert.deepEqual(checkSource(types, "import { type Task } from '../api/tasks'"), [])
  assert.deepEqual(checkSource(types, "export type { Task } from '../api/tasks'"), [])
})

test('detects runtime cycles through Vue scripts and directory imports', () => {
  const sources = {
    'shared/index.ts': "export { default } from './Panel.vue'",
    'shared/Panel.vue': "<script setup lang='ts'>import { load } from './load'</script>",
    'shared/load.ts': "export const load = () => import('../shared')",
  }
  const errors = checkProject(Object.keys(sources), file => sources[file])
  assert.equal(errors.length, 1)
  assert.match(errors[0], /Dependency cycle: .*Panel\.vue.*load\.ts/)
})

test('type-only imports do not close a runtime cycle', () => {
  const sources = {
    'a.ts': "import type { B } from './b'",
    'b.ts': "import './a'",
  }
  assert.deepEqual(checkProject(Object.keys(sources), file => sources[file]), [])
})

test('only declared route files may lazy-load module views', () => {
  const view = "import('../modules/grades/views/GradesView.vue')"
  assert.deepEqual(checkSource('router/assessmentRoutes.ts', view), [])
  assert.equal(checkSource('router/otherRoutes.ts', view).length, 1)
  assert.equal(checkSource('router/assessmentRoutes.ts', "import '../modules/grades/views/GradesView.vue'").length, 1)
})
