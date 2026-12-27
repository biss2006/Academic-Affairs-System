import { ref, toRef, type Ref } from "vue";

export function useCursorPaging(query: { page: number }, loading: Ref<boolean>, loadPage: () => Promise<void>) {
  const cursors = ref<string[]>([]);
  const nextCursor = ref<string>();
  const hasMore = ref(false);
  async function nextPage() {
    if (!nextCursor.value || loading.value) return;
    cursors.value.push(nextCursor.value);
    query.page++;
    await loadPage();
  }

  async function previousPage() {
    if (!cursors.value.length || loading.value) return;
    cursors.value.pop();
    query.page--;
    await loadPage();
  }

  function resetCursor() {
    query.page = 1;
    cursors.value = [];
    nextCursor.value = undefined;
  }

  return { page: toRef(query, "page"), cursors, nextCursor, hasMore, nextPage, previousPage, resetCursor };
}
