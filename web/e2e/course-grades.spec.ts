import { expect, test } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

test('preserves grade edits, finds missing entries, and exports the submitted sheet', async ({ page }) => {
  const user = {
    id: 'teacher', userName: 'teacher', displayName: '测试教师', roles: ['Teacher'],
    permissions: [], effectiveDataScope: 'Self',
  }
  const task = {
    id: 'task', courseCode: 'CS101', courseName: '程序设计', taskNumber: 'CS101-01',
    teacherNames: [user.displayName], classNames: ['测试班'],
    sheet: { id: 'sheet', status: 'Draft', completedCount: 40, passedCount: 30 },
  }
  const records = [
    { id: 'first', studentNumber: '001', name: '第一页学生', regularScore: 70 },
    { id: 'second', studentNumber: '002', name: '第二页学生', regularScore: 75 },
  ]
  const incompleteRecord = { id: 'incomplete', studentNumber: '003', name: '待补录学生', regularScore: null as number | null }
  const requests: string[] = []
  let rejectNextSave = true
  const saveHeld = Promise.withResolvers<void>()
  await page.addInitScript(savedUser => {
    localStorage.setItem('jiaowu_token', 'test-token')
    localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
    localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
    localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
  }, user)
  await page.route(url => url.pathname.startsWith('/api/'), async route => {
    const request = route.request()
    const { pathname, searchParams } = new URL(request.url())
    switch (pathname) {
      case '/api/auth/me': return route.fulfill({ json: user })
      case '/api/base-data/terms':
      case '/api/plugins/runtime':
      case '/api/grade-appeals':
        return route.fulfill({ json: [] })
      case '/api/grades/sheets':
        return route.fulfill({ json: { items: [task], total: 1 } })
      case '/api/grades/sheets/sheet': {
        const recordPage = Number(searchParams.get('recordPage'))
        const missingOnly = searchParams.get('missingRequiredOnly') === 'true'
        const visibleRecord = missingOnly ? incompleteRecord : records[recordPage - 1]
        requests.push(`page:${recordPage}${missingOnly ? ':missing' : ''}`)
        return route.fulfill({ json: {
          canEdit: task.sheet.status === 'Draft',
          sheet: {
            ...task, ...task.sheet, termName: '测试学期', evaluationMethod: 'Percentage',
            finalWeight: 70, regularWeight: 30, items: [],
            recordPage, rosterTotal: 51, recordTotal: missingOnly ? 1 : 51,
            records: [{
              ...visibleRecord, finalScore: 80, examStatus: 'Normal',
              result: null, notes: null, itemScores: [],
            }],
          },
        } })
      }
      case '/api/grades/sheets/sheet/records': {
        const [record] = request.postDataJSON().records
        requests.push(`save:${record.id}:${record.regularScore}`)
        if (rejectNextSave) {
          rejectNextSave = false
          return route.fulfill({ status: 409, json: { detail: '测试保存失败' } })
        }
        if (record.regularScore === 91) await saveHeld.promise
        const savedRecord = [...records, incompleteRecord].find(existing => existing.id === record.id)!
        savedRecord.regularScore = record.regularScore
        return route.fulfill({ json: {} })
      }
      case '/api/grades/sheets/sheet/submit':
        requests.push('submit')
        if (incompleteRecord.regularScore == null) {
          return route.fulfill({ status: 409, json: {
            code: 'grades.required_entries_missing', detail: '仍有学生缺少必填成绩分项',
          } })
        }
        task.sheet.status = 'Submitted'
        return route.fulfill({ json: {} })
      case '/api/grades/sheets/sheet/export.xlsx':
        if (searchParams.get('columnsOnly') === 'true') {
          return route.fulfill({ json: ['学号', '总评成绩'] })
        }
        expect(searchParams.get('columns')).toBe('1,0')
        expect(searchParams.get('format')).toBe('txt')
        return route.fulfill({ contentType: 'text/plain; charset=utf-8', body: '总评成绩\t学号\n86\t001' })
      default: return route.fulfill({ json: {} })
    }
  })

  await page.clock.install()
  await page.goto('/grades')
  await page.getByRole('button', { name: /CS101-01.*程序设计/ }).click()
  const regularScore = page.locator('[data-score-column="0"]').getByRole('spinbutton')
  const secondPage = page.locator('.grade-record-pagination').getByText('2', { exact: true })
  const stats = page.locator('.grade-register-ruler b')
  await expect(stats).toHaveText(['51', '40', '77.0', '75%'])
  await regularScore.fill('89')
  await regularScore.press('Tab')
  await expect(stats).toHaveText(['51', '40', '82.7', '75%'])
  await secondPage.click()
  await expect(page.getByText('测试保存失败')).toBeVisible()
  await expect(regularScore).toHaveValue('89')
  expect(requests).toEqual(['page:1', 'save:first:89'])

  await secondPage.click()
  await expect(regularScore).toHaveValue('75')
  await expect(stats).toHaveText(['51', '40', '78.5', '75%'])
  expect(requests.slice(-2)).toEqual(['save:first:89', 'page:2'])

  await regularScore.fill('91')
  await regularScore.press('Tab')
  await page.clock.fastForward(60_000)
  await expect.poll(() => requests.at(-1)).toBe('save:second:91')
  await regularScore.fill('75')
  await regularScore.press('Tab')
  saveHeld.resolve()
  await page.clock.fastForward(60_000)
  await expect.poll(() => requests.at(-1)).toBe('save:second:75')

  await regularScore.fill('96')
  await regularScore.press('Tab')
  await page.getByRole('button', { name: '提交审核', exact: true }).click()
  await page.getByRole('button', { name: '确认提交', exact: true }).click()
  const missingFilter = page.getByRole('button', { name: '仅看待补录' })
  await expect(missingFilter).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByText('待补录：平时分')).toBeVisible()
  await expect(page.getByText('匹配 1 人 · 第 1 页')).toBeVisible()
  expect(requests.slice(4)).toEqual([
    'save:second:91', 'save:second:75', 'save:second:96', 'submit', 'page:1:missing',
  ])
  await missingFilter.click()
  await expect(missingFilter).toHaveAttribute('aria-pressed', 'false')
  await expect(page.getByText('第一页学生')).toBeVisible()
  await missingFilter.click()
  await expect(page.getByText('待补录学生')).toBeVisible()

  await regularScore.fill('0')
  await regularScore.press('Tab')
  await expect(page.getByText('待补录：平时分')).toHaveCount(0)
  await page.getByRole('button', { name: '提交审核', exact: true }).click()
  await page.getByRole('button', { name: '确认提交', exact: true }).click()
  await expect(page.getByText('成绩单已提交审核')).toBeVisible()
  await expect(page.getByText('第一页学生')).toBeVisible()
  expect(requests.slice(-3)).toEqual(['save:incomplete:0', 'submit', 'page:1'])

  await page.getByRole('button', { name: '导出课程成绩' }).click()
  const exportDialog = page.getByRole('dialog', { name: '自定义导出' })
  await exportDialog.getByRole('button', { name: '上移' }).last().click()
  await exportDialog.getByText('TXT', { exact: true }).click()
  const downloadPending = page.waitForEvent('download')
  await exportDialog.getByRole('button', { name: '导出结果', exact: true }).click()
  expect((await downloadPending).suggestedFilename()).toBe('课程成绩-CS101-CS101-01.txt')
})
