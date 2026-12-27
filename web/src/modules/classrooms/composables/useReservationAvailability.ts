import { computed, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'

interface TermOption {
  id: string
  name: string
  startDate: string
  endDate: string
  isCurrent: boolean
  hasPublishedTimetable: boolean
}

interface CampusOption {
  id: string
  code: string
  name: string
}

interface BuildingOption {
  id: string
  code: string
  name: string
  campusId: string
}

interface ClassroomOption {
  id: string
  code: string
  name: string
  buildingId: string
  capacity: number
  roomType: string
}

interface AvailableClassroom extends ClassroomOption {
  buildingName: string
  campusId: string
  campusName: string
}

interface TimeSlot {
  periodNumber: number
  name: string
  startTime: string
  endTime: string
}

interface Applicant {
  id: string
  displayName: string
  collegeId: string
  collegeName: string
}

function todayText() {
  const formatter = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Shanghai',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  })
  return formatter.format(new Date())
}

function initialReservationDate(term?: TermOption) {
  const today = todayText()
  if (!term) return today
  if (today < term.startDate) return term.startDate
  if (today > term.endDate) return ''
  return today
}

export function useReservationAvailability() {
  const { t } = useI18n()
  const availabilityLoading = ref(false)
  const applicant = ref<Applicant | null>(null)
  const applicantProblem = ref('')
  const terms = ref<TermOption[]>([])
  const campuses = ref<CampusOption[]>([])
  const buildings = ref<BuildingOption[]>([])
  const timeSlots = ref<TimeSlot[]>([])
  const availableRooms = ref<AvailableClassroom[]>([])
  const availabilityChecked = ref(false)
  const form = reactive({
    academicTermId: '',
    reservationDate: '',
    campusId: '',
    buildingId: '',
    classroomId: '',
    startPeriod: 1,
    periodCount: 2,
    attendeeCount: 1,
    purpose: '',
    contactPhone: '',
    notes: '',
  })

  const selectedTerm = computed(() =>
    terms.value.find((term) => term.id === form.academicTermId),
  )
  const filteredBuildings = computed(() =>
    buildings.value.filter((building) =>
      !form.campusId || building.campusId === form.campusId,
    ),
  )
  const availablePeriodCounts = computed(() => {
    const enabled = new Set(timeSlots.value.map((slot) => slot.periodNumber))
    const counts: number[] = []
    for (let count = 1; count <= 6; count += 1) {
      if (!enabled.has(form.startPeriod + count - 1)) break
      counts.push(count)
    }
    return counts
  })

  let optionsRequest = 0
  let availabilityRequest = 0
  const optionsLoading = ref(false)

  function invalidateAvailability() {
    availabilityRequest++
    availabilityLoading.value = false
    availabilityChecked.value = false
    availableRooms.value = []
    form.classroomId = ''
  }

  async function loadOptions(termId?: string) {
    invalidateAvailability()
    const request = ++optionsRequest
    optionsLoading.value = true
    try {
      const { data } = await http.get('/classroom-reservations/options', {
        params: termId ? { academicTermId: termId } : {},
      })
      if (request !== optionsRequest) return
      applicant.value = data.applicant
      applicantProblem.value = data.applicantProblem ?? ''
      terms.value = data.terms
      campuses.value = data.campuses
      buildings.value = data.buildings
      timeSlots.value = data.timeSlots
      const nextTermId = termId || data.selectedTermId || ''
      form.academicTermId = nextTermId
      if (!timeSlots.value.some((slot) => slot.periodNumber === form.startPeriod)) {
        form.startPeriod = timeSlots.value[0]?.periodNumber ?? 1
      }
      if (!availablePeriodCounts.value.includes(form.periodCount)) {
        form.periodCount = availablePeriodCounts.value[0] ?? 1
      }
      if (!form.reservationDate ||
          form.reservationDate < (selectedTerm.value?.startDate ?? '') ||
          form.reservationDate > (selectedTerm.value?.endDate ?? '9999-12-31')) {
        form.reservationDate = initialReservationDate(selectedTerm.value)
      }
    } catch (error) {
      if (request !== optionsRequest) return
      form.academicTermId = ''
      ElMessage.error(apiErrorMessage(error))
    } finally {
      if (request === optionsRequest) optionsLoading.value = false
    }
  }

  function changeCampus() {
    if (form.buildingId &&
        !filteredBuildings.value.some((building) => building.id === form.buildingId)) {
      form.buildingId = ''
    }
    invalidateAvailability()
  }

  function isDateDisabled(value: Date) {
    const term = selectedTerm.value
    if (!term) return true
    const date = [
      value.getFullYear(),
      String(value.getMonth() + 1).padStart(2, '0'),
      String(value.getDate()).padStart(2, '0'),
    ].join('-')
    return date < todayText() || date < term.startDate || date > term.endDate
  }

  async function queryAvailability() {
    if (!form.academicTermId || !form.reservationDate) {
      ElMessage.warning(t('classroomReservation.selectTermDate'))
      return
    }
    if (optionsLoading.value) return
    const request = ++availabilityRequest
    availabilityLoading.value = true
    try {
      const { data } = await http.get('/classroom-reservations/availability', {
        params: {
          academicTermId: form.academicTermId,
          reservationDate: form.reservationDate,
          startPeriod: form.startPeriod,
          periodCount: form.periodCount,
          campusId: form.campusId || undefined,
          buildingId: form.buildingId || undefined,
          attendeeCount: form.attendeeCount,
        },
      })
      if (request !== availabilityRequest) return
      availableRooms.value = data.items
      availabilityChecked.value = true
      if (!availableRooms.value.some((room) => room.id === form.classroomId)) {
        form.classroomId = ''
      }
      if (availableRooms.value.length === 0) {
        ElMessage.warning(t('classroomReservation.noRooms'))
      }
    } catch (error) {
      if (request !== availabilityRequest) return
      invalidateAvailability()
      ElMessage.error(apiErrorMessage(error))
    } finally {
      if (request === availabilityRequest) availabilityLoading.value = false
    }
  }

  function roomLabel(room: AvailableClassroom) {
    return t('classroomReservation.roomLabel', { campus: room.campusName, building: room.buildingName, room: room.name, capacity: room.capacity })
  }


  return {
    availabilityLoading, optionsLoading, applicant, applicantProblem, terms, campuses, timeSlots,
    availableRooms, availabilityChecked, form, filteredBuildings, availablePeriodCounts,
    invalidateAvailability, loadOptions, changeCampus, isDateDisabled, queryAvailability, roomLabel,
  }
}
