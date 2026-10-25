import http from './http'

export async function fetchAllPagedItems<T = any>(
  url: string,
  params: Record<string, unknown> = {},
  pageSize = 100,
): Promise<T[]> {
  const items: T[] = []
  let page = 1

  for (;;) {
    const response = await http.get(url, { params: { ...params, page, pageSize } })
    const batch = (response.data?.items ?? []) as T[]
    items.push(...batch)
    const total = Number(response.data?.total ?? items.length)
    if (batch.length === 0 || items.length >= total) return items
    page++
  }
}
