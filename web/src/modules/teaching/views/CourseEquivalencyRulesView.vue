<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { ElMessage, ElMessageBox } from 'element-plus'
import http, { apiErrorMessage } from '../../../api/http'

const rows = ref<any[]>([])
const courses = ref<any[]>([])
const form = reactive({ originalCourseId: '', substituteCourseId: '', effectiveGrade: undefined as number | undefined, notes: '' })
const loading = ref(false)
const { t } = useI18n()

async function load() {
  loading.value = true
  try {
    const [ruleResponse, courseResponse] = await Promise.all([
      http.get('/course-equivalency-rules'),
      http.get('/curriculum-plans/course-options'),
    ])
    rows.value = ruleResponse.data
    courses.value = courseResponse.data
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
  finally { loading.value = false }
}

async function create() {
  if (!form.originalCourseId || !form.substituteCourseId) return ElMessage.warning(t('equivalency.messages.selectCourses'))
  try {
    await http.post('/course-equivalency-rules', { ...form, isEnabled: true, majorId: null })
    form.originalCourseId = ''; form.substituteCourseId = ''; form.effectiveGrade = undefined; form.notes = ''
    ElMessage.success(t('equivalency.messages.created'))
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function toggle(row: any) {
  try {
    await http.put(`/course-equivalency-rules/${row.id}`, { originalCourseId: row.originalCourseId, substituteCourseId: row.substituteCourseId, majorId: row.majorId, effectiveGrade: row.effectiveGrade, notes: row.notes, isEnabled: !row.isEnabled })
    await load()
  } catch (error) { ElMessage.error(apiErrorMessage(error)) }
}

async function remove(row: any) {
  try {
    await ElMessageBox.confirm(
      t('equivalency.messages.deleteConfirm', { substitute: row.substituteCourseName, original: row.originalCourseName }),
      t('equivalency.messages.deleteTitle'),
      { type: 'warning', confirmButtonText: t('equivalency.delete'), cancelButtonText: t('equivalency.cancel') },
    )
    await http.delete(`/course-equivalency-rules/${row.id}`)
    ElMessage.success(t('equivalency.messages.deleted'))
    await load()
  } catch (error: any) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  }
}
onMounted(load)
</script>

<template>
  <div class="page-stack equivalency-page" v-loading="loading">
    <section class="page-intro"><div><span class="section-kicker">{{ t('displayLabels.equivalencyRules') }}</span><h2>{{ t('equivalency.title') }}</h2><p>{{ t('equivalency.description') }}</p></div></section>
    <el-card><el-form :inline="true" @submit.prevent="create"><el-form-item :label="t('equivalency.original')"><el-select v-model="form.originalCourseId" filterable :placeholder="t('equivalency.selectCourse')" style="width:240px"><el-option v-for="course in courses" :key="course.id" :label="`${course.code} · ${course.name}`" :value="course.id" /></el-select></el-form-item><el-form-item :label="t('equivalency.substitute')"><el-select v-model="form.substituteCourseId" filterable :placeholder="t('equivalency.selectCourse')" style="width:240px"><el-option v-for="course in courses" :key="course.id" :label="`${course.code} · ${course.name}`" :value="course.id" /></el-select></el-form-item><el-form-item :label="t('equivalency.grade')"><el-input-number v-model="form.effectiveGrade" :min="2000" :max="2100" controls-position="right" :placeholder="t('equivalency.all')" /></el-form-item><el-form-item :label="t('equivalency.notes')"><el-input v-model="form.notes" maxlength="500" /></el-form-item><el-button type="primary" native-type="submit">{{ t('equivalency.create') }}</el-button></el-form></el-card>
    <el-table :data="rows" stripe><el-table-column :label="t('equivalency.relationship')" min-width="300"><template #default="{ row }">{{ row.substituteCourseCode }} {{ row.substituteCourseName }} → {{ row.originalCourseCode }} {{ row.originalCourseName }}</template></el-table-column><el-table-column :label="t('equivalency.scope')" min-width="160"><template #default="{ row }">{{ row.majorName || t('equivalency.allMajors') }} · {{ row.effectiveGrade || t('equivalency.allGrades') }}</template></el-table-column><el-table-column prop="notes" :label="t('equivalency.notes')" min-width="180" /><el-table-column :label="t('equivalency.status')" width="130"><template #default="{ row }"><el-switch :model-value="row.isEnabled" :active-text="t('equivalency.enabled')" :inactive-text="t('equivalency.disabled')" @change="toggle(row)" /></template></el-table-column><el-table-column :label="t('equivalency.actions')" width="85" fixed="right"><template #default="{ row }"><el-button link type="danger" @click="remove(row)">{{ t('equivalency.delete') }}</el-button></template></el-table-column></el-table>
  </div>
</template>

<style scoped>
@media (max-width: 600px) {
  .equivalency-page :deep(.el-form--inline) { display: grid; grid-template-columns: minmax(0, 1fr); }
  .equivalency-page :deep(.el-form--inline .el-form-item) { display: flex; width: 100%; margin-right: 0; flex-direction: column; align-items: stretch; }
  .equivalency-page :deep(.el-form--inline .el-form-item__content),
  .equivalency-page :deep(.el-form--inline .el-select),
  .equivalency-page :deep(.el-form--inline .el-input),
  .equivalency-page :deep(.el-form--inline .el-input-number) { width: 100%; min-width: 0; }
  .equivalency-page > .el-card :deep(.el-button) { width: 100%; margin-left: 0; }
}
</style>
