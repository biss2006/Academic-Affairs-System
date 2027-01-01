import { getDisplayLocale } from '../../../i18n'
import { useI18n } from 'vue-i18n'
import { computed, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'
import { useAuthStore } from '../../../stores/auth'
import type { PagedResponse, Reservation } from '../types/reservations'
import { useReservationAvailability } from '../composables/useReservationAvailability'

export function useClassroomReservationsPage() {
  const { t } = useI18n()

  const auth = useAuthStore()
  const isCollegeAdmin = computed(() =>
    auth.user?.roles.includes('CollegeAdmin') ?? false,
  )
  const route = useRoute()
  const activeTab = ref<'mine' | 'review'>(route.query.tab === 'review' && isCollegeAdmin.value ? 'review' : 'mine')
  const mineLoading = ref(false)
  const reviewLoading = ref(false)
  let mineRequest = 0
  let reviewRequest = 0
  const submitting = ref(false)
  const {
    availabilityLoading, optionsLoading, applicant, applicantProblem, terms, campuses, timeSlots,
    availableRooms, availabilityChecked, form, filteredBuildings, availablePeriodCounts,
    invalidateAvailability, loadOptions, changeCampus, isDateDisabled, queryAvailability, roomLabel,
  } = useReservationAvailability()
  const mine = ref<Reservation[]>([])
  const mineTotal = ref(0)
  const minePage = ref(1)
  const reviewItems = ref<Reservation[]>([])
  const reviewTotal = ref(0)
  const reviewPage = ref(1)
  const pageSize = 12
  const reviewStatus = ref<Reservation['status'] | ''>('Submitted')

  const statusMeta = computed<Record<Reservation['status'], { label: string; type: 'warning' | 'success' | 'danger' | 'info' }>>(() => ({
    Submitted: { label: t('classroomReservation.submitted'), type: 'warning' },
    Approved: { label: t('classroomReservation.approved'), type: 'success' },
    Rejected: { label: t('classroomReservation.rejected'), type: 'danger' },
    Cancelled: { label: t('classroomReservation.cancelled'), type: 'info' },
  }))

  function statusInfo(status: unknown) {
    return statusMeta.value[status as Reservation['status']]
      ?? { label: t('classroomReservation.unknown'), type: 'info' as const }
  }

  async function submitReservation() {
    if (submitting.value || availabilityLoading.value || optionsLoading.value) return
    if (!applicant.value) {
      ElMessage.error(applicantProblem.value || t('classroomReservation.noCollege'))
      return
    }
    if (!availabilityChecked.value || !form.classroomId) {
      ElMessage.warning(t('classroomReservation.selectRoom'))
      return
    }
    if (!form.purpose.trim() || !form.contactPhone.trim()) {
      ElMessage.warning(t('classroomReservation.requiredFields'))
      return
    }
    submitting.value = true
    try {
      await http.post('/classroom-reservations', {
        academicTermId: form.academicTermId,
        classroomId: form.classroomId,
        reservationDate: form.reservationDate,
        startPeriod: form.startPeriod,
        periodCount: form.periodCount,
        attendeeCount: form.attendeeCount,
        purpose: form.purpose.trim(),
        contactPhone: form.contactPhone.trim(),
        notes: form.notes.trim() || null,
      })
      ElMessage.success(t('classroomReservation.submittedMessage'))
      form.purpose = ''
      form.notes = ''
      invalidateAvailability()
      activeTab.value = 'mine'
      minePage.value = 1
      await loadMine()
    } catch (error) {
      ElMessage.error(apiErrorMessage(error))
    } finally {
      submitting.value = false
    }
  }

  async function loadMine() {
    const request = ++mineRequest
    mineLoading.value = true
    try {
      const { data } = await http.get<PagedResponse>('/classroom-reservations/mine', {
        params: { page: minePage.value, pageSize },
      })
      if (request !== mineRequest) return
      mine.value = data.items
      mineTotal.value = data.total
    } catch (error) {
      if (request === mineRequest) ElMessage.error(apiErrorMessage(error))
    } finally {
      if (request === mineRequest) mineLoading.value = false
    }
  }

  async function loadReview() {
    if (!isCollegeAdmin.value) return
    const request = ++reviewRequest
    reviewLoading.value = true
    try {
      const { data } = await http.get<PagedResponse>('/classroom-reservations/review', {
        params: {
          status: reviewStatus.value || undefined,
          page: reviewPage.value,
          pageSize,
        },
      })
      if (request !== reviewRequest) return
      reviewItems.value = data.items
      reviewTotal.value = data.total
    } catch (error) {
      if (request === reviewRequest) ElMessage.error(apiErrorMessage(error))
    } finally {
      if (request === reviewRequest) reviewLoading.value = false
    }
  }

  async function changeTab(name: string | number) {
    activeTab.value = name as 'mine' | 'review'
    if (activeTab.value === 'review') await loadReview()
  }

  async function cancelReservation(item: Reservation | Record<string, any>) {
    try {
      await ElMessageBox.confirm(
        item.status === 'Approved'
          ? t('classroomReservation.cancelApproved')
          : t('classroomReservation.cancelPending'),
        t('classroomReservation.cancelTitle'),
        { type: 'warning', confirmButtonText: t('classroomReservation.confirmCancel'), cancelButtonText: t('classroomReservation.keep') },
      )
      await http.post(`/classroom-reservations/${item.id}/cancel`)
      ElMessage.success(t('classroomReservation.cancelledMessage'))
      await loadMine()
    } catch (error) {
      if (error === 'cancel' || error === 'close') return
      ElMessage.error(apiErrorMessage(error))
    }
  }

  async function approveReservation(item: Reservation | Record<string, any>) {
    try {
      await ElMessageBox.confirm(
        t('classroomReservation.approveConfirm', { name: item.applicantName, building: item.buildingName, room: item.classroomName }),
        t('classroomReservation.approveTitle'),
        { type: 'success', confirmButtonText: t('classroomReservation.approve'), cancelButtonText: t('classroomReservation.back') },
      )
      await http.post(`/classroom-reservations/${item.id}/approve`, { comment: null })
      ElMessage.success(t('classroomReservation.approvedMessage'))
      await loadReview()
    } catch (error) {
      if (error === 'cancel' || error === 'close') return
      ElMessage.error(apiErrorMessage(error))
    }
  }

  async function rejectReservation(item: Reservation | Record<string, any>) {
    try {
      const result = await ElMessageBox.prompt(
        t('classroomReservation.rejectPrompt'),
        t('classroomReservation.rejectTitle'),
        {
          inputType: 'textarea',
          inputPlaceholder: t('classroomReservation.reasonPlaceholder'),
          inputValidator: (value) => value.trim().length > 0 || t('classroomReservation.reasonRequired'),
          confirmButtonText: t('classroomReservation.confirmReject'),
          cancelButtonText: t('classroomReservation.back'),
          type: 'warning',
        },
      )
      await http.post(`/classroom-reservations/${item.id}/reject`, {
        comment: result.value.trim(),
      })
      ElMessage.success(t('statusChanges.messages.rejected'))
      await loadReview()
    } catch (error) {
      if (error === 'cancel' || error === 'close') return
      ElMessage.error(apiErrorMessage(error))
    }
  }

  function periodText(item: Reservation | Record<string, any>) {
    const end = item.startPeriod + item.periodCount - 1
    return item.periodCount === 1
      ? t('classroomReservation.singlePeriod', { start: item.startPeriod })
      : t('classroomReservation.periodRange', { start: item.startPeriod, end })
  }

  function formatDateTime(value?: string) {
    return value ? new Date(value).toLocaleString(getDisplayLocale(), { hour12: false }) : '—'
  }

  onMounted(async () => {
    try {
      await Promise.all([loadOptions(), loadMine(), ...(activeTab.value === 'review' ? [loadReview()] : [])])
    } catch (error) {
      ElMessage.error(apiErrorMessage(error))
    }
  })

  return {
    t, auth, isCollegeAdmin, activeTab, mineLoading, reviewLoading, submitting, availabilityLoading,
    optionsLoading, applicant, applicantProblem, terms, campuses, timeSlots, availableRooms,
    availabilityChecked, form, filteredBuildings, availablePeriodCounts, invalidateAvailability,
    loadOptions, changeCampus, isDateDisabled, queryAvailability, roomLabel, mine, mineTotal,
    minePage, reviewItems, reviewTotal, reviewPage, pageSize, reviewStatus, statusInfo,
    submitReservation, loadMine, loadReview, changeTab, cancelReservation, approveReservation,
    rejectReservation, periodText, formatDateTime,
  }
}
