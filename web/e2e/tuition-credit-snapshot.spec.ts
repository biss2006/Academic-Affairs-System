import { expect, test } from '@playwright/test'

test.use({ serviceWorkers: 'block' })

for (const role of ['Student', 'AcademicAdmin'] as const) {
  for (const hasSnapshot of [true, false]) {
    test(`${role} sees ${hasSnapshot ? 'saved' : 'unavailable'} credit details`, async ({ page }) => {
      const user = { id: 'user-1', userName: 'user', displayName: '测试用户', roles: [role], permissions: [], effectiveDataScope: 'All' }
      await page.addInitScript(savedUser => {
        localStorage.setItem('jiaowu_token', 'test-token')
        localStorage.setItem('jiaowu_user', JSON.stringify(savedUser))
        localStorage.setItem('jiaowu_access_expires_at', '2099-01-01T00:00:00Z')
        localStorage.setItem('jiaowu_session_expires_at', '2099-01-01T00:00:00Z')
      }, user)
      const bill = { id: 'bill-1', termName: '秋季', studentName: '测试学生', studentNumber: '20260101', baseTuition: 100, basePaid: 0, creditCount: 3, creditFee: 300, creditPaid: 0, accommodationFee: 50, accommodationPaid: 0, reconciliationAdjustment: 0, adjustmentPaid: 0, isPayable: true }
      const course = { courseCode: 'C01', courseName: '计算时的课程', credits: 3, sources: ['Class'] }
      let historyRequests = 0
      await page.route(url => url.pathname.startsWith('/api/'), route => {
        const path = new URL(route.request().url()).pathname
        if (path === '/api/auth/me') return route.fulfill({ json: user })
        if (path === '/api/plugins/runtime') return route.fulfill({ json: [{ id: 'mingxu.campus-services', isEnabled: true, navigationPaths: [], capabilities: [] }] })
        if (path === '/api/tuition/mine') return route.fulfill({ json: [bill] })
        if (path === '/api/tuition/mine/payments') return route.fulfill({ json: [] })
        if (path === '/api/tuition/terms') return route.fulfill({ json: [{ id: 'term-1', name: '秋季', isCurrent: true, setting: { status: 'CreditsLocked', creditUnitPrice: 100 } }] })
        if (path === '/api/tuition/bills') return route.fulfill({ json: { items: [bill], total: 1 } })
        if (path === '/api/tuition/bills/bill-1/credit-details') return route.fulfill({ json: { creditCount: 3, creditFee: 300, hasSnapshot, creditUnitPrice: hasSnapshot ? 100 : null, courses: hasSnapshot ? [course] : [] } })
        if (path === '/api/tuition/bills/bill-1/credit-history') {
          historyRequests++
          return route.fulfill({ json: hasSnapshot ? [{ id: 'snapshot-1', creditCount: 3, creditFee: 300, creditUnitPrice: 100, calculatedAt: '2026-11-21T00:00:00Z', calculatedByUserId: 'operator-1', courses: [course] }] : [] })
        }
        if (path === '/api/fee-catalog' || path.endsWith('/payments')) return route.fulfill({ json: [] })
        return route.fulfill({ json: {} })
      })
      await page.goto('/tuition')
      await page.getByRole('button', { name: '学分明细' }).first().click()
      const dialog = page.getByRole('dialog', { name: '学分费课程明细' })
      if (hasSnapshot) {
        await expect(dialog.getByText('计算时的课程')).toBeVisible()
        await expect(dialog.getByText(/计算时每学分单价/)).toBeVisible()
        if (role === 'AcademicAdmin') {
          await dialog.getByText('计算历史').click()
          await dialog.locator('.el-table__expand-icon').click()
          await expect(dialog.getByText('operator-1')).toBeVisible()
          await expect(dialog.getByText('计算时的课程')).toHaveCount(2)
        }
      } else {
        await expect(dialog.getByText(/该账单没有保存历史计费快照/)).toBeVisible()
        await expect(dialog.getByText('计算时的课程')).toHaveCount(0)
      }
      expect(historyRequests).toBe(role === 'AcademicAdmin' ? 1 : 0)
    })
  }
}
