import { nextTick, onBeforeUnmount, onMounted, ref, watch, type Ref } from 'vue'
import http from '../../../api/http'

interface Place { name: string; campusName: string; buildingName?: string; code: string }
interface VenueBoard {
  today: string
  term?: string
  classroom?: Place
  building?: Place
  entries?: {
    startPeriod: number; periodCount: number; courseName: string; isReservation: boolean
    classNames?: string[]; teacherNames?: string[]
  }[]
  rooms?: (Place & { freePeriods: number[] })[]
  announcements?: { id: string; title: string; content: string; isUrgent: boolean }[]
  slots?: { periodNumber: number; startsAt: string; endsAt: string }[]
}

export function useVenueRefresh(type: Ref<string>, id: Ref<string>, fitPage: () => void) {
  const data = ref<VenueBoard>()
  let refreshTimer = 0
  let controller: AbortController | undefined
  let disposed = false

  function scheduleRefresh() {
    window.clearTimeout(refreshTimer)
    const today = data.value?.today
    const boundaries = (data.value?.slots ?? []).flatMap((slot) => [slot.startsAt, slot.endsAt])
      .map((time: string) => new Date(`${today}T${time}`).getTime())
      .filter((time: number) => time > Date.now())
    const nextBoundary = boundaries.length ? Math.min(...boundaries) : Number.POSITIVE_INFINITY
    // Keep approved reservations and timetable changes reasonably fresh, while refreshing immediately after a class boundary.
    const delay = Math.max(1_000, Math.min(60_000, nextBoundary - Date.now() + 1_000))
    refreshTimer = window.setTimeout(() => void refresh(), delay)
  }

  async function refresh() {
    if (disposed || controller) return
    window.clearTimeout(refreshTimer)
    const request = new AbortController()
    controller = request
    try {
      const result = await http.get<VenueBoard>(`/venue-displays/${type.value}s/${id.value}`, {
        skipAuthSession: true, signal: request.signal,
      })
      if (request.signal.aborted) return
      data.value = result.data
      await nextTick()
      if (request.signal.aborted) return
      fitPage()
      scheduleRefresh()
    } catch {
      // Keep the last successful screen during transient network failures.
      if (!request.signal.aborted) refreshTimer = window.setTimeout(() => void refresh(), 15_000)
    } finally {
      if (controller === request) controller = undefined
    }
  }

  function stop() {
    window.clearTimeout(refreshTimer)
    controller?.abort()
    controller = undefined
  }

  function visible() {
    if (!document.hidden) void refresh()
  }

  watch([type, id], () => {
    stop()
    data.value = undefined
    void refresh()
  })
  onMounted(() => {
    document.addEventListener('visibilitychange', visible)
    void refresh()
  })
  onBeforeUnmount(() => {
    disposed = true
    document.removeEventListener('visibilitychange', visible)
    stop()
  })
  return data
}
