import { expect, test } from '@playwright/test'
import { moduleSession, switchLanguage } from './module-session'

test.use({ serviceWorkers: 'block' })

const batches = '**/api/comprehensive-assessments/batches'
const scheduledAt = '2026-03-01T08:00:00'
test.beforeEach(async ({ page }) => {
  await moduleSession(page, 'SuperAdmin', 'mingxu.comprehensive-assessment')
  await page.route(batches, route => route.fulfill({ json: [{
    id: 'spring', name: '春季综测', status: 'Draft', resultCount: 1, liveCalculatedAt: scheduledAt,
    scheduleNodes: [{ id: 'start', nodeType: 'PlanPublish', status: 'Completed', scheduledAt }],
    dimensionLocks: [],
  }] }))
  await page.route(batches + '/spring/result-filter-options', route => route.fulfill({
    json: { grades: [2025], colleges: [], majors: [], classes: [] },
  }))
})

test('final review supersedes a pending estimate and exports the applied filters', async ({ page }) => {
  const live = batches + '/spring/live-results?*'
  const { promise: delayed, resolve: release } = Promise.withResolvers<void>()
  await page.route(live, async route => {
    await delayed
    await route.fulfill({ json: { items: [{ name: '旧估算' }], total: 1 } })
  })
  await page.route(batches + '/spring/results?*', route => {
    const params = new URL(route.request().url()).searchParams
    const name = params.get('grade') === '2025' ? '筛选结果' : '正式名单'
    return route.fulfill({ json: { items: [{ name, totalScore: 90 }], total: 1 } })
  })
  const exports: URLSearchParams[] = []
  await page.route(batches + '/spring/export.xlsx?*', route => {
    const params = new URL(route.request().url()).searchParams
    exports.push(params)
    return params.has('columnsOnly') ? route.fulfill({ json: ['姓名', '总分'] }) : route.fulfill({ body: 'test' })
  })
  await page.goto('/comprehensive-assessments')
  const started = page.waitForRequest(live)
  await page.getByRole('button', { name: '查看实时结果' }).click()
  await started
  const cancelled = page.waitForEvent('requestfailed', req => req.url().includes('/live-results?'))
  await page.getByRole('button', { name: '查看正式结果' }).click()
  await cancelled
  release()
  const panel = page.locator('.result-review')
  await expect(panel).toContainText('正式名单')
  await panel.locator('.el-select').first().click()
  await page.getByRole('option', { name: /2025/ }).click()
  await panel.getByRole('button', { name: '应用筛选' }).click()
  await expect(panel).toContainText('筛选结果')
  await panel.getByRole('button', { name: '导出当前筛选' }).click()
  const download = page.waitForEvent('download')
  await page.getByRole('dialog').getByRole('button', { name: '导出结果', exact: true }).click()
  expect((await download).suggestedFilename()).toContain('春季综测')
  expect(exports.map(p => p.get('grade'))).toEqual(['2025', '2025'])
  expect(exports.every(p => !p.has('page'))).toBe(true)
})

test('completed schedule nodes stay disabled and retain their value on save', async ({ page }) => {
  const writes: unknown[] = []
  await page.route(batches + '/spring/schedule', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/comprehensive-assessments')
  await page.getByRole('button', { name: '调整节点' }).click()
  const dialog = page.getByRole('dialog')
  const dates = dialog.locator('.schedule-form input')
  await expect(dates.first()).toBeDisabled()
  await expect(dates.nth(1)).toBeEnabled()
  await switchLanguage(page, true)
  await expect(dates.first()).toBeDisabled()
  await switchLanguage(page, false)
  await dialog.getByRole('button', { name: '保存调整' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([{ nodes: [{ nodeType: 1, scheduledAt, executionMode: 1 }], dimensionLocks: [] }])
})

test('new scheme starts clean after editing and preserves the draft across locale switches', async ({ page }) => {
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  const writes: unknown[] = []
  await page.route('**/api/comprehensive-assessments/schemes', route => {
    if (route.request().method() === 'POST') {
      writes.push(route.request().postDataJSON())
      return route.fulfill({ status: 204 })
    }
    return route.fulfill({ json: [{ id: 'old', status: 'Draft', name: '旧草稿', version: 4,
      publicityDays: 5, dimensions: [], rules: [], rankingScope: 'Major' }] })
  })
  await page.goto('/comprehensive-assessments')
  await page.getByRole('tab', { name: '测评方案' }).click()
  await page.getByRole('button', { name: '编辑', exact: true }).click()
  const dialog = page.getByRole('dialog')
  const name = dialog.locator('.form-grid input').first()
  await expect(name).toHaveValue('旧草稿')
  await dialog.getByRole('button', { name: '取消' }).click()
  await expect(dialog).toBeHidden()
  await page.getByRole('button', { name: '新建方案' }).click()
  await expect(name).not.toHaveValue('旧草稿')
  await name.fill('秋季新方案')
  await switchLanguage(page, true)
  await expect(name).toHaveValue('秋季新方案')
  await switchLanguage(page, false)
  await dialog.getByRole('button', { name: '保存草稿' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([expect.objectContaining({ name: '秋季新方案', version: 1,
    dimensions: expect.arrayContaining([expect.objectContaining({ code: 'academic', weight: 60 })]) })])
})

test('college review validates score bounds and requires rejection reasons', async ({ page }) => {
  const writes: unknown[] = []
  const rows = ['first', 'second'].map(id => ({ id, title: id, status: 'CounselorApproved',
    claimedScore: 9, dimensionMaxScore: 10 }))
  await page.route('**/api/comprehensive-assessments/declarations/pending?*', route =>
    route.fulfill({ json: { items: rows.slice(writes.length), total: rows.length - writes.length } }))
  await page.route('**/api/comprehensive-assessments/declarations/*/review', route => {
    writes.push([new URL(route.request().url()).pathname.split('/').at(-2), route.request().postDataJSON()])
    return route.fulfill({ status: 204 })
  })
  await page.goto('/comprehensive-assessments?tab=reviews')
  await page.getByRole('row').filter({ hasText: 'first' }).getByRole('button', { name: '通过', exact: true }).click()
  const prompt = page.getByRole('dialog', { name: '核定分值' })
  const confirm = prompt.getByRole('button', { name: '确定' })
  await prompt.locator('input').fill('11')
  await confirm.click()
  await expect(prompt).toContainText('分值必须在')
  await prompt.locator('input').fill('8')
  await confirm.click()
  const approval = page.getByRole('dialog', { name: '审核通过' })
  await approval.locator('textarea').fill('核定为八分')
  await approval.getByRole('button', { name: '确定' }).click()
  await expect(page.getByRole('row').filter({ hasText: 'first' })).toHaveCount(0)
  await page.getByRole('button', { name: '驳回', exact: true }).click()
  const rejection = page.getByRole('dialog', { name: '驳回材料' })
  const reject = rejection.getByRole('button', { name: '确定' })
  await reject.click()
  await expect(rejection).toContainText('驳回时必须填写原因')
  await rejection.locator('textarea').fill('请补充证明')
  await reject.click()
  await expect(page.getByRole('row').filter({ hasText: 'second' })).toHaveCount(0)
  expect(writes).toEqual([
    ['first', { approved: true, approvedScore: 8, comment: '核定为八分' }],
    ['second', { approved: false, approvedScore: null, comment: '请补充证明' }],
  ])
})

test('batch creation uses the published scheme and its dimension locks', async ({ page }) => {
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route('**/api/comprehensive-assessments/schemes', route => route.fulfill({ json: [
    { id: 'draft', name: '草稿', status: 1, version: 2, dimensions: [] },
    { id: 'live', name: '生效方案', status: 'Published', version: 1, dimensions: [{ id: 'academic' }] },
  ] }))
  const writes: unknown[] = []
  await page.route(batches, route => {
    if (route.request().method() === 'GET') return route.fallback()
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/comprehensive-assessments')
  await page.getByRole('button', { name: '新建计划' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog).toContainText('生效方案')
  await dialog.locator('.form-grid .el-input__inner').first().fill('春季新计划')
  await dialog.getByPlaceholder('如 2026-2027').fill('2026-2027')
  await dialog.getByRole('button', { name: '创建计划' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([expect.objectContaining({ name: '春季新计划', academicYear: '2026-2027',
    schemeId: 'live', scheduleNodes: [], dimensionLocks: [{ dimensionId: 'academic', plannedLockAt: null }] })])
})

test('student can appeal an individual publicized result but not an already published result', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.comprehensive-assessment')
  const writes: unknown[] = []
  await page.route('**/api/comprehensive-assessments/mine', route => route.fulfill({ json:
    ['Published', 'Publicizing'].map(status => ({ id: status, status, batchId: 'batch-' + status,
      batchName: status, totalScore: 90, details: [{ id: 'detail-' + status, name: '学业' }] })),
  }))
  await page.route('**/api/comprehensive-assessments/appeals', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/comprehensive-assessments')
  await expect(page.locator('.result-card')).toHaveCount(2)
  await page.getByRole('button', { name: '对此项申诉' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.locator('textarea').fill('请复核学业成绩')
  await switchLanguage(page, true)
  await expect(dialog.locator('textarea')).toHaveValue('请复核学业成绩')
  await switchLanguage(page, false)
  await dialog.getByRole('button', { name: '提交申诉' }).click()
  await expect(dialog).toBeHidden()
  expect(writes).toEqual([{ batchId: 'batch-Publicizing', resultDetailId: 'detail-Publicizing', reason: '请复核学业成绩' }])
})

test('appeal review retains the deep link filter and requires a decision comment', async ({ page }) => {
  const writes: unknown[] = []
  const filters: (string | null)[] = []
  await page.route('**/api/comprehensive-assessments/appeals?*', route => {
    filters.push(new URL(route.request().url()).searchParams.get('id'))
    return route.fulfill({ json: { total: 1, items: [{ id: 'appeal', status: writes.length ? 2 : 'Submitted',
      reason: '复核分数', reviewComment: writes.length ? '重新计分' : '' }] } })
  })
  await page.route('**/api/comprehensive-assessments/appeals/appeal/review', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/comprehensive-assessments?tab=appeals&id=appeal')
  const approve = page.getByRole('button', { name: '支持', exact: true })
  await approve.click()
  const dialog = page.getByRole('dialog', { name: '支持申诉' })
  const confirm = dialog.getByRole('button', { name: '确定' })
  await confirm.click()
  await expect(dialog).toContainText('必须填写处理意见')
  await dialog.locator('textarea').fill('重新计分')
  await confirm.click()
  await expect(page.locator('tbody')).toContainText('重新计分')
  await expect(approve).toHaveCount(0)
  expect(filters).toEqual(['appeal', 'appeal'])
  expect(writes).toEqual([{ approved: true, comment: '重新计分' }])
})

test('final publication requires confirmation and never requests a forced release', async ({ page }) => {
  const writes: unknown[] = []
  await page.route(batches, route => route.fulfill({ json: [{
    id: 'spring', name: '春季综测', status: writes.length ? 'Published' : 'Publicizing',
    calculationStatus: 'Succeeded', calculatedAt: scheduledAt, publicityStartsAt: '2026-03-02T08:00:00',
    scheduleNodes: [], dimensionLocks: [],
  }] }))
  await page.route(batches + '/spring/publish', route => {
    writes.push(route.request().postDataJSON())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/comprehensive-assessments')
  const publish = page.getByRole('button', { name: '正式发布', exact: true })
  await publish.click()
  await expect(page.getByRole('dialog')).toBeVisible()
  expect(writes).toEqual([])
  await page.getByRole('dialog').getByRole('button', { name: '确定' }).click()
  await expect(publish).toHaveCount(0)
  expect(writes).toEqual([expect.objectContaining({ force: false })])
})

test('student revises rejected evidence with an attachment, submits and withdraws', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.comprehensive-assessment')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  await page.route(batches, route => route.fulfill({ json: [
    { id: 'spring', name: '春季', status: 'Collecting', rules: [{ id: 'award', category: '竞赛', level: '校级', score: 3 }] },
    { id: 'fall', name: '秋季', status: 2, rules: [] },
    { id: 'closed', name: '已结束', status: 'Collecting',
      scheduleNodes: [{ nodeType: 'DeclarationClose', scheduledAt: '2000-01-01T00:00:00Z' }] },
  ] }))
  const root = '**/api/comprehensive-assessments/declarations/'
  const actions: string[] = []
  let body = ''
  await page.route('**/api/approval-attachments/policy/AssessmentDeclaration', route =>
    route.fulfill({ json: { allowedExtensions: '.pdf', maxFileBytes: 1048576, maxFileCount: 2 } }))
  await page.route(root + 'mine', route => route.fulfill({ json: [{
    id: 'entry', comprehensiveAssessmentBatchId: 'spring', comprehensiveAssessmentRuleId: 'award',
    title: '竞赛材料', occurredOn: '2026-01-01', status: ['Rejected', 'Draft', 'Submitted', 'Withdrawn'][actions.length],
  }] }))
  await page.route(root + 'entry/*', route => {
    const request = route.request()
    if (request.method() === 'PUT') body = request.postDataBuffer()?.toString() ?? ''
    actions.push(request.method() + ' ' + request.url().split('/').pop())
    return route.fulfill({ status: 204 })
  })
  await page.goto('/comprehensive-assessments')
  const dialog = page.getByRole('dialog')
  await page.getByRole('button', { name: '申报加分材料' }).click()
  const selects = dialog.locator('.el-select')
  await selects.nth(1).click()
  await page.getByRole('option', { name: /竞赛/ }).click()
  await selects.first().click()
  await expect(page.getByRole('option', { name: '已结束' })).toHaveCount(0)
  await page.getByRole('option', { name: '秋季' }).click()
  await expect(selects.nth(1)).not.toContainText('竞赛')
  await dialog.getByRole('button', { name: '取消' }).click()
  await expect(dialog).toBeHidden()
  await page.getByRole('button', { name: '修改后重报' }).click()
  await expect(selects.first().getByRole('combobox')).toBeDisabled()
  await dialog.locator('textarea').fill('补充证明')
  const file = dialog.locator('input[type=file]')
  await expect(file).toBeEnabled()
  await file.setInputFiles({ name: 'award.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4') })
  await switchLanguage(page, true)
  await expect(dialog.locator('textarea')).toHaveValue('补充证明')
  await switchLanguage(page, false)
  await dialog.getByRole('button', { name: '保存草稿' }).click()
  await expect(dialog).toBeHidden()
  for (const value of ['award.pdf', '补充证明', 'spring', '竞赛材料', '2026-01-01']) expect(body).toContain(value)
  await page.getByRole('button', { name: '提交', exact: true }).click()
  const withdraw = page.getByRole('button', { name: '撤回', exact: true })
  await withdraw.click()
  await dialog.getByRole('button', { name: '确定' }).click()
  await expect(withdraw).toHaveCount(0)
  expect(actions).toEqual(['PUT with-attachments', 'POST submit', 'POST withdraw'])
})

test('live results show the next milestone and no appeal action in either language', async ({ page }) => {
  await moduleSession(page, 'Student', 'mingxu.comprehensive-assessment')
  await page.route('**/api/comprehensive-assessments/mine/live', route => route.fulfill({ json: [{
    id: 'live', batchName: '春季', estimatedTotalScore: 81, calculatedAt: '2026-01-01T00:00:00Z',
    scheduleNodes: [{ nodeType: 1, scheduledAt: '2001-01-01T00:00:00Z' },
      { nodeType: 9, scheduledAt: '2099-01-01T00:00:00Z' }],
    details: [{ id: 'item', name: '学业', rawScore: 90, weightedScore: 81, weight: 90, isLocked: true, lockVersion: 2 }],
  }] }))
  await page.goto('/comprehensive-assessments')
  const card = page.locator('.live-card')
  await expect(card).toContainText('实时预估')
  await expect(card.locator('.next-node')).toContainText('公示开始')
  await expect(card.locator('button')).toHaveCount(0)
  await switchLanguage(page, true)
  await expect(card).toContainText('Live estimate')
  await switchLanguage(page, false)
  await expect(card).toContainText('实时预估')
})
