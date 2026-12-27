import { computed, watch, ref, type Ref } from "vue";
import { scheduleType } from "../schedule";
import { batchStatus } from "./useBatchLabels";
import type { DeclarationBatch } from "../types/declarations";

function isDeclarationOpen(batch: DeclarationBatch, now: number) {
  const nodes = batch.scheduleNodes ?? [];
  const open = nodes.find(
    (x) => scheduleType(x.nodeType) === 4,
  )?.scheduledAt;
  const close = nodes.find(
    (x) => scheduleType(x.nodeType) === 5,
  )?.scheduledAt;
  return open || close
    ? (!open || now >= new Date(open).getTime()) &&
        (!close || now <= new Date(close).getTime())
    : batchStatus(batch.status) === 2;
}

export function useDeclarationWindow(batches: Readonly<Ref<DeclarationBatch[]>>, active: Readonly<Ref<boolean>>) {
  const now = ref(Date.now());
  watch(active, (enabled, _, onCleanup) => {
    if (!enabled) return;
    now.value = Date.now();
    const timer = setInterval(() => { now.value = Date.now(); }, 60_000);
    onCleanup(() => clearInterval(timer));
  }, { immediate: true });
  return computed(() => batches.value.filter(batch => isDeclarationOpen(batch, now.value)));
}
