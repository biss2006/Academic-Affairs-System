export function enumCode(value: string | number, map: Record<string, number>) {
  return typeof value === "number" ? value : (map[value] ?? Number(value));
}
