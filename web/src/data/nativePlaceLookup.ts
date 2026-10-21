import { chinaPostcodeRows } from './chinaPostcodes.generated'
import { loadNativePlaceRows } from './nativePlaceData'

type NativePlace = { id: number, pid: number, deep: number, name: string }

const postcodeByDistrictCode = new Map(chinaPostcodeRows)

async function loadPlaces() {
  const rows = await loadNativePlaceRows()
  const places = rows.map(([id, pid, deep, name]) => ({ id, pid, deep, name }))
  return {
    places,
    placesById: new Map(places.map((place) => [place.id, place])),
  }
}

let placesPromise: ReturnType<typeof loadPlaces> | undefined

function getPlaces() {
  placesPromise ??= loadPlaces().catch((error: unknown) => {
    placesPromise = undefined
    throw error
  })
  return placesPromise
}

function pathFor(place: NativePlace, placesById: Map<number, NativePlace>) {
  const path = [place]
  let parent = placesById.get(place.pid)
  while (parent) {
    path.unshift(parent)
    parent = placesById.get(parent.pid)
  }
  return path
}

export async function districtCodeForNativePlace(value: string) {
  const { places, placesById } = await getPlaces()
  const normalized = value.trim()
  const place = places.find((item) =>
    item.deep >= 2 && pathFor(item, placesById).map((entry) => entry.name).join(' / ') === normalized,
  )
  const district = place && pathFor(place, placesById)[2]
  return district && /^\d{6}$/.test(String(district.id)) ? String(district.id) : undefined
}

export async function nativePlaceForDistrictCode(districtCode: string) {
  const { placesById } = await getPlaces()
  const district = placesById.get(Number(districtCode))
  return district?.deep === 2 ? pathFor(district, placesById).map((place) => place.name).join(' / ') : undefined
}

export async function postcodeForNativePlace(value: string) {
  const districtCode = await districtCodeForNativePlace(value)
  return districtCode ? postcodeByDistrictCode.get(districtCode) : undefined
}

export async function nativePlaceCandidatesForPostcode(postcode: string) {
  const query = postcode.replace(/\D/g, '').slice(0, 6)
  if (query.length !== 4 && query.length !== 6) return []
  const candidates = await Promise.all(chinaPostcodeRows
    .filter(([, value]) => query.length === 6 ? value === query : value.startsWith(query))
    .map(([districtCode]) => nativePlaceForDistrictCode(districtCode))
  )
  const resolved = candidates
    .filter((value): value is string => Boolean(value))
  return [...new Set(resolved)]
}
