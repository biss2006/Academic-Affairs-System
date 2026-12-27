import { expect, test } from '@playwright/test'
import { moduleSession } from './module-session'

test.use({ serviceWorkers: 'block' })

test('facility editor reads named room flags and saves the combined value', async ({ page }) => {
  await moduleSession(page, 'SuperAdmin')
  await page.route('**/api/licenses/status', route => route.fulfill({ json: { isLicensed: true } }))
  const room = {
    id: 'room', code: 'R01', name: '实验一室', buildingId: 'building', isEnabled: true,
    capacity: 45, floor: 1, teachingVenueNature: 'GeneralClassroom, Laboratory',
  }
  const saves: unknown[] = []
  await page.route('**/api/base-data/buildings', route => route.fulfill({ json: [
    { id: 'building', campusName: '北校区', name: '教学楼' },
  ] }))
  await page.route('**/api/base-data/classrooms?*', route => route.fulfill({ json: { items: [room], total: 1 } }))
  await page.route('**/api/base-data/classrooms/room', route => {
    saves.push(route.request().postDataJSON())
    return route.fulfill({ json: {} })
  })
  await page.goto('/base-data/facilities')
  await page.locator('.data-tabs button').filter({ hasText: '教室' }).last().click()
  await page.getByRole('button', { name: '编辑', exact: true }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog.getByRole('checkbox', { name: '实验室' })).toBeChecked()
  await dialog.getByText('普通教室', { exact: true }).click()
  await dialog.locator('.el-dialog__footer .el-button--primary').click()
  await expect.poll(() => saves).toEqual([expect.objectContaining({
    buildingId: 'building', teachingVenueNature: 2, capacity: 45,
  })])
})
