export interface TimetableEntry {
  id: string;
  teachingTaskId?: string;
  isExperiment?: boolean;
  isExam?: boolean;
  dayOfWeek: number;
  startPeriod: number;
  periodCount: number;
}

interface Lane { index: number; count: number }

export function entryKey(entry: TimetableEntry) {
  const kind = entry.isExperiment
    ? "experiment"
    : entry.isExam
      ? "exam"
      : "course";
  return `${kind}-${entry.id}-${entry.teachingTaskId ?? ""}`;
}

export function timetableLanes(entries: TimetableEntry[]) {
  const layouts = new Map<string, Lane>();
  const ordered = entries.slice().sort((a, b) =>
    a.dayOfWeek - b.dayOfWeek ||
    a.startPeriod - b.startPeriod ||
    b.periodCount - a.periodCount ||
    String(a.id).localeCompare(String(b.id)),
  );
  let cluster: TimetableEntry[] = [];
  let clusterEnd = -1;

  const placeCluster = () => {
    if (!cluster.length) return;
    const laneEnds: number[] = [];
    const placed = cluster.map((item) => {
      const start = item.startPeriod;
      const end = item.startPeriod + item.periodCount;
      let index = laneEnds.findIndex((laneEnd) => laneEnd <= start);
      if (index === -1) {
        index = laneEnds.length;
        laneEnds.push(end);
      } else {
        laneEnds[index] = end;
      }
      return { item, index };
    });
    const count = Math.max(1, laneEnds.length);
    placed.forEach(({ item, index }) =>
      layouts.set(entryKey(item), { index, count }),
    );
  };

  ordered.forEach((item) => {
    const itemEnd = item.startPeriod + item.periodCount;
    if (cluster.length && (cluster[0].dayOfWeek !== item.dayOfWeek || item.startPeriod >= clusterEnd)) {
      placeCluster();
      cluster = [];
      clusterEnd = -1;
    }
    cluster.push(item);
    clusterEnd = Math.max(clusterEnd, itemEnd);
  });
  placeCluster();
  return layouts;
}

export function withLaneStyle(
  entry: TimetableEntry,
  layouts: Map<string, Lane>,
  base: Record<string, string>,
) {
  const lane = layouts.get(entryKey(entry)) ?? { index: 0, count: 1 };
  return {
    ...base,
    width: `calc(${100 / lane.count}% - 8px)`,
    marginLeft: `calc(${(100 / lane.count) * lane.index}% + 4px)`,
  };
}
