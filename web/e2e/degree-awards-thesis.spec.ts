import { expect, test } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

for (const policy of [
  { value: 'PublishedPassed', label: '最终通过且成绩已发布' },
  { value: 'ArchivedPassed', label: '最终通过、成绩已发布且定稿归档锁定' },
]) {
  test(`degree batch explicitly selects ${policy.value} and shows the thesis snapshot`, async ({ page }) => {
    const user = { id: 'admin', userName: 'admin', displayName: '教务', roles: ['AcademicAdmin'], permissions: [], effectiveDataScope: 'All' }
    await page.addInitScript(value => {
      localStorage.setItem('jiaowu_token', 'test-token')
      localStorage.setItem('jiaowu_user', JSON.stringify(value))
      localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
      localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
    }, user)
    let created = false
    const batch = { id: 'degree', name: '2030届学位审核', graduationYear: 2030, degreeName: '工学学士', minimumGradePoint: 2, status: 'Draft', calculationStatus: 'Succeeded', thesisRequirement: policy.value, resultCount: 1, notGrantedCount: 1, grantedCount: 0, overrideCount: 0 }
    await page.route(url => url.pathname.startsWith('/api/'), route => {
      const path = new URL(route.request().url()).pathname
      if (path === '/api/auth/me') return route.fulfill({ json: user })
      if (path === '/api/plugins/runtime') return route.fulfill({ json: [{ id: 'mingxu.graduation', isEnabled: true, navigationPaths: [], capabilities: [] }] })
      if (path === '/api/degree-awards/batches') {
        if (route.request().method() === 'POST') {
          expect(route.request().postDataJSON()).toMatchObject({ thesisRequirement: policy.value })
          created = true
          return route.fulfill({ json: { id: batch.id } })
        }
        return route.fulfill({ json: created ? [batch] : [] })
      }
      if (path === '/api/degree-awards/batches/degree/calculate') return route.fulfill({ status: 202, json: { id: batch.id } })
      if (path === '/api/degree-awards/batches/degree') return route.fulfill({ json: {
        ...batch, results: { total: 1, hasMore: false, items: [{ id: 'result', studentNumber: '001', name: '学生', averageGradePoint: 3, calculatedConclusion: 'NotGranted', conclusion: 'NotGranted', exceptionReason: route.request().headers()['accept-language']?.startsWith('en') ? 'The final thesis result or score has not been published.' : '论文最终结果或成绩尚未发布。', thesisTitle: '校园研究', thesisStatus: 'Unpublished', thesisScore: null }] },
      } })
      return route.fulfill({ json: [] })
    })
    await page.goto('/degree-awards')
    await page.getByRole('button', { name: '新建授予批次', exact: true }).click()
    const dialog = page.getByRole('dialog', { name: '新建授予批次' })
    await dialog.getByLabel('论文审核条件').press('ArrowDown')
    await page.getByRole('option', { name: policy.label, exact: true }).click()
    await dialog.getByRole('button', { name: '建立并计算', exact: true }).click()
    await expect(page.getByText('论文：结果未发布 · 已发布成绩：—', { exact: true })).toBeVisible()
    await expect(page.getByText('校园研究', { exact: true })).toBeVisible()
    if (policy.value === 'PublishedPassed') {
      await page.getByRole('combobox', { name: '语言', exact: true }).press('ArrowDown')
      await page.getByRole('option', { name: 'English', exact: true }).click()
      await expect(page.getByText('Thesis: Result unpublished · Published score: —', { exact: true })).toBeVisible()
      await expect(page.getByText('The final thesis result or score has not been published.', { exact: true })).toBeVisible()
      await page.getByRole('combobox', { name: 'Language', exact: true }).press('ArrowDown')
      await page.getByRole('option', { name: '简体中文', exact: true }).click()
      await expect(page.getByText('论文：结果未发布 · 已发布成绩：—', { exact: true })).toBeVisible()
      await expect(page.getByText('论文最终结果或成绩尚未发布。', { exact: true })).toBeVisible()
    }
    expect(created).toBe(true)
  })
}
