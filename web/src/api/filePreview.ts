import { ElMessage, ElMessageBox } from 'element-plus'
import { translate } from '../i18n'
import http, { apiErrorMessage } from './http'

const previewExtension = /\.(docx?|docm|xlsx?|xls[mb]|pptx?|pptm|ppsx?|od[stp]|wps|et|dps|rtf|csv|pdf)$/i

interface PreviewLaunch {
  url: string
  form: Record<string, string> | null
}

function download(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = name
  document.body.appendChild(anchor)
  anchor.click()
  anchor.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

export async function openDocument(blob: Blob, name: string) {
  if (!previewExtension.test(name) || !blob.size) return download(blob, name)
  const availability = await http.get<{ enabled: boolean; maxFileBytes: number }>('/file-preview/availability')
    .then(response => response.data)
    .catch(() => undefined)
  if (!availability?.enabled || blob.size > availability.maxFileBytes) return download(blob, name)
  try {
    await ElMessageBox.confirm(name, translate('filePreview.openFile'), {
      confirmButtonText: translate('filePreview.preview'),
      cancelButtonText: translate('filePreview.download'),
      distinguishCancelAndClose: true,
    })
  } catch (action) {
    if (action === 'cancel') download(blob, name)
    return
  }
  const tab = window.open('about:blank', '_blank')
  if (!tab) {
    ElMessage.warning(translate('filePreview.popupBlocked'))
    return download(blob, name)
  }
  tab.opener = null
  try {
    const payload = new FormData()
    payload.append('file', blob, name)
    const { data } = await http.post<PreviewLaunch>('/file-preview/sessions', payload, { timeout: 60000 })
    const target = new URL(data.url)
    if (target.protocol !== 'https:' || target.username || target.password) throw new Error('Invalid preview URL')
    if (tab.closed) return
    const referrer = tab.document.createElement('meta')
    referrer.name = 'referrer'
    referrer.content = 'no-referrer'
    tab.document.head.append(referrer)
    if (!data.form) {
      const link = tab.document.createElement('a')
      link.href = target.href
      link.rel = 'noreferrer'
      tab.document.body.append(link)
      link.click()
      return
    }
    const form = tab.document.createElement('form')
    form.method = 'post'
    form.action = target.href
    for (const [key, value] of Object.entries(data.form)) {
      const input = tab.document.createElement('input')
      input.type = 'hidden'
      input.name = key
      input.value = value
      form.append(input)
    }
    tab.document.body.append(form)
    form.submit()
  } catch (error) {
    tab.close()
    ElMessage.warning(translate('filePreview.downloadAfterFailure', { reason: apiErrorMessage(error) }))
    download(blob, name)
  }
}
