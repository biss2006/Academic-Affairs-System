import { computed, onUnmounted, reactive, ref } from "vue";
import { fetchOptions, fetchResults } from "../api/results";
import { safe } from "../api/safe";
import type { ResultBatch, ResultFilters, ResultMode, ResultOptions, ResultRow } from "../types/results";

export function useAssessmentResults(loaded: () => void) {
  const selectedBatch = ref<ResultBatch>();
  const resultMode = ref<ResultMode>("final");
  const results = ref<ResultRow[]>([]);
  const resultTotal = ref(0);
  const resultPage = ref(1);
  const resultFilterOptions = ref<ResultOptions>({ grades: [], colleges: [], majors: [], classes: [] });
  const resultFilters = reactive<ResultFilters>({});
  const appliedFilters = ref<ResultFilters>({});
  let pending: AbortController | undefined;
  onUnmounted(() => pending?.abort());

  const resultMajors = computed(() =>
    resultFilterOptions.value.majors.filter(
      (x) =>
        !resultFilters.collegeId || x.collegeId === resultFilters.collegeId,
    ),
  );
  const resultClasses = computed(() =>
    resultFilterOptions.value.classes.filter(
      (x) =>
        (!resultFilters.grade || x.grade === resultFilters.grade) &&
        (!resultFilters.majorId
          ? !resultFilters.collegeId ||
            resultMajors.value.some((m) => m.id === x.majorId)
          : x.majorId === resultFilters.majorId),
    ),
  );

  async function loadResultPage(row: ResultBatch, page: number, mode: ResultMode) {
    pending?.abort();
    pending = new AbortController();
    const { signal } = pending;
    const changed = row.id !== selectedBatch.value?.id;
    const filters = changed ? {} : { ...resultFilters };
    await safe(async () => {
      try {
        const options = changed ? await fetchOptions(row.id, signal) : resultFilterOptions.value;
        if (signal.aborted) return;
        const data = await fetchResults(row.id, mode, page, filters, signal);
        if (signal.aborted) return;
        if (changed) clearFilters();
        resultFilterOptions.value = options;
        selectedBatch.value = row;
        resultMode.value = mode;
        resultPage.value = page;
        results.value = data.items ?? [];
        resultTotal.value = data.total ?? 0;
        appliedFilters.value = filters;
        loaded();
      } catch (error) {
        if (!signal.aborted) throw error;
      }
    });
  }

  function clearFilters() {
    resultFilters.keyword = undefined;
    resultFilters.grade = undefined;
    resultFilters.collegeId = undefined;
    resultFilters.majorId = undefined;
    resultFilters.classId = undefined;
  }

  function reloadResults(page = 1) {
    if (selectedBatch.value) return loadResultPage(selectedBatch.value, page, resultMode.value);
  }

  return {
    selectedBatch, resultMode, results, resultPage, resultTotal, resultFilterOptions,
    resultFilters, appliedFilters, resultMajors, resultClasses, reloadResults, clearFilters,
    openResults: (row: ResultBatch) => loadResultPage(row, 1, "final"),
    openLiveResults: (row: ResultBatch) => loadResultPage(row, 1, "live"),
  };
}
