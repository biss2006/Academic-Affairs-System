import nativePlacesUrl from './nativePlaces.generated.json?url'

export type NativePlaceRow = readonly [id: number, pid: number, deep: number, name: string]

let rowsPromise: Promise<readonly NativePlaceRow[]> | undefined

export function loadNativePlaceRows() {
  rowsPromise ??= fetch(nativePlacesUrl)
    .then(async (response) => {
      if (!response.ok) {
        throw new Error(`籍贯数据加载失败：${response.status}`)
      }
      return await response.json() as readonly NativePlaceRow[]
    })
    .catch((error: unknown) => {
      rowsPromise = undefined
      throw error
    })
  return rowsPromise
}
