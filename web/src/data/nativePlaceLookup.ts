import { nativePlaceRows } from './nativePlaces.generated'
import { chinaPostcodeRows } from './chinaPostcodes.generated'

type NativePlace = { id: number, pid: number, deep: number, name: string }

const places = nativePlaceRows.map(([id, pid, deep, name]) => ({ id, pid, deep, name }))
const placesById = new Map(places.map((place) => [place.id, place]))
const postcodeByDistrictCode = new Map(chinaPostcodeRows)

function pathFor(place: NativePlace) {
  const path = [place]
  let parent = placesById.get(place.pid)
  while (parent) {
    path.unshift(parent)
    parent = placesById.get(parent.pid)
  }
  return path
}

export function districtCodeForNativePlace(value: string) {
  const normalized = value.trim()
  const place = places.find((item) =>
    item.deep >= 2 && pathFor(item).map((entry) => entry.name).join(' / ') === normalized,
  )
  const district = place && pathFor(place)[2]
  return district && /^\d{6}$/.test(String(district.id)) ? String(district.id) : undefined
}

export function nativePlaceForDistrictCode(districtCode: string) {
  const district = placesById.get(Number(districtCode))
  return district?.deep === 2 ? pathFor(district).map((place) => place.name).join(' / ') : undefined
}

export function postcodeForNativePlace(value: string) {
  const districtCode = districtCodeForNativePlace(value)
  return districtCode ? postcodeByDistrictCode.get(districtCode) : undefined
}

export function nativePlaceCandidatesForPostcode(postcode: string) {
  const query = postcode.replace(/\D/g, '').slice(0, 6)
  if (query.length !== 4 && query.length !== 6) return []
  const candidates = chinaPostcodeRows
    .filter(([, value]) => query.length === 6 ? value === query : value.startsWith(query))
    .map(([districtCode]) => nativePlaceForDistrictCode(districtCode))
    .filter((value): value is string => Boolean(value))
  return [...new Set(candidates)]
}
