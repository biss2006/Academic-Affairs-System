import { computed, ref } from 'vue'

interface College { id: string; name: string }
interface Major { id: string; name: string; collegeId: string }
interface AdministrativeClass { id: string; name: string; grade: number; majorId: string; majorName: string }

export function useResultFilters() {
  const keyword = ref('')
  const conclusionFilter = ref('')
  const grade = ref<number>()
  const collegeId = ref('')
  const majorId = ref('')
  const administrativeClassId = ref('')
  const colleges = ref<College[]>([])
  const majors = ref<Major[]>([])
  const classes = ref<AdministrativeClass[]>([])
  const grades = computed(() => [...new Set(classes.value.map((item) => item.grade))].sort((a, b) => b - a))
  const filteredMajors = computed(() => majors.value.filter((item) => !collegeId.value || item.collegeId === collegeId.value))
  const filteredClasses = computed(() => classes.value.filter((item) =>
    (!grade.value || item.grade === grade.value) &&
    (!collegeId.value || filteredMajors.value.some((major) => major.id === item.majorId)) &&
    (!majorId.value || item.majorId === majorId.value)))
  function resultFilterParams() {
    return {
      keyword: keyword.value.trim() || undefined,
      conclusion: conclusionFilter.value || undefined,
      grade: grade.value || undefined,
      collegeId: collegeId.value || undefined,
      majorId: majorId.value || undefined,
      administrativeClassId: administrativeClassId.value || undefined,
    }
  }
  function onCollegeChange() { majorId.value = ''; administrativeClassId.value = '' }
  function onMajorChange() { administrativeClassId.value = '' }

  return {
    keyword, conclusionFilter, grade, collegeId, majorId, administrativeClassId,
    colleges, majors, classes, grades, filteredMajors, filteredClasses,
    resultFilterParams, onCollegeChange, onMajorChange,
  }
}
