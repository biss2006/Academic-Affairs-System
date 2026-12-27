<script setup lang="ts">
import { reactive, ref, toRefs } from "vue";
import { useI18n } from "vue-i18n";
import http, { apiErrorMessage } from "../../../api/http";
import { downloadApiFile } from "../../../api/excel";
import { academicTermLabel, type AcademicTermLike } from "../../../utils/academicTerms";

interface CategoryMapping {
  id: string;
  collegeId: string;
  academicTermId: string;
  moodleCategoryId: number;
}

const props = defineProps<{
  academicTermId?: string;
  terms: AcademicTermLike[];
  courseColleges: { id: string; name: string }[];
  manageableCourses: { id: string; code: string; name: string }[];
  reload: () => Promise<void>;
}>();
const { terms, manageableCourses } = toRefs(props);
const { t } = useI18n();
const moodleCategoryDialog = ref(false);
const moodleCategoryMappings = ref<CategoryMapping[]>([]);
const moodleCategoryForm = reactive<{ collegeId: string; academicTermId: string; moodleCategoryId: number | undefined }>({ collegeId: '', academicTermId: '', moodleCategoryId: undefined });
const moodleCategorySaving = ref(false);
const moodleLinkBatchDialog = ref(false);
const moodleLinkBatchForm = reactive({ academicTermId: '', courseId: '', url: '' });
const moodleLinkBatchSaving = ref(false);
const moodleCourseExportDialog = ref(false);
const moodleCourseExportLoading = ref(false);
const moodleCourseExportForm = reactive({ academicTermId: '', courseId: '', courseShortName: '', includeTeachers: false, teacherRole: 'teacher' });

function openMoodleCourseExport() {
  Object.assign(moodleCourseExportForm, { academicTermId: props.academicTermId ?? '', courseId: '', courseShortName: '', includeTeachers: false, teacherRole: 'teacher' });
  moodleCourseExportDialog.value = true;
}
async function exportMoodleCourseRoster() {
  const { academicTermId, courseId, courseShortName, includeTeachers, teacherRole } = moodleCourseExportForm;
  if (!academicTermId || !courseId || !courseShortName.trim() || (includeTeachers && !teacherRole.trim())) {
    ElMessage.warning(t('moodle.courseExportRequired')); return;
  }
  moodleCourseExportLoading.value = true;
  try {
    await downloadApiFile(`/course-selections/courses/${courseId}/roster/moodle.csv`, t('moodle.courseRosterFile'), { params: { academicTermId, courseShortName: courseShortName.trim(), includeTeachers, teacherRole: teacherRole.trim() } });
    moodleCourseExportDialog.value = false;
  } catch (error) { ElMessage.error(apiErrorMessage(error)); }
  finally { moodleCourseExportLoading.value = false; }
}

function openMoodleLinkBatch() {
  Object.assign(moodleLinkBatchForm, { academicTermId: props.academicTermId ?? '', courseId: '', url: '' });
  moodleLinkBatchDialog.value = true;
}
async function bindMoodleCourseBatch() {
  const { academicTermId, courseId, url } = moodleLinkBatchForm;
  if (!academicTermId || !courseId || !url.trim()) { ElMessage.warning(t('moodle.batchLinkRequired')); return; }
  moodleLinkBatchSaving.value = true;
  try {
    const { data } = await http.get('/teaching-tasks/moodle-course/batch-preview', { params: { academicTermId, courseId } });
    if (!data.eligible) { ElMessage.info(t('moodle.batchLinkNone', { total: data.total, skipped: data.skipped })); return; }
    const course = manageableCourses.value.find(item => item.id === courseId);
    const term = terms.value.find(item => item.id === academicTermId);
    await ElMessageBox.confirm(t('moodle.batchLinkConfirm', { course: course?.name ?? '', term: term ? academicTermLabel(term) : '', url: url.trim(), total: data.total, count: data.eligible, skipped: data.skipped }), t('moodle.batchLink'), { type: 'warning' });
    const result = await http.put('/teaching-tasks/moodle-course/batch', { academicTermId, courseId, url });
    ElMessage.success(t('moodle.batchLinkDone', { count: result.data.updated }));
    moodleLinkBatchDialog.value = false;
    await props.reload();
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)); }
  finally { moodleLinkBatchSaving.value = false; }
}

async function loadMoodleCategories() {
  try { moodleCategoryMappings.value = (await http.get('/moodle-courses/category-mappings')).data; }
  catch (error) { ElMessage.error(apiErrorMessage(error)); }
}
async function openMoodleCategories() {
  moodleCategoryDialog.value = true;
  moodleCategoryForm.academicTermId = props.academicTermId ?? '';
  await loadMoodleCategories();
}
async function saveMoodleCategory() {
  if (!moodleCategoryForm.collegeId || !moodleCategoryForm.academicTermId || !moodleCategoryForm.moodleCategoryId) {
    ElMessage.warning(t('moodle.categoryRequired')); return;
  }
  moodleCategorySaving.value = true;
  try {
    await http.put('/moodle-courses/category-mappings', moodleCategoryForm);
    ElMessage.success(t('moodle.saved'));
    await loadMoodleCategories();
  } catch (error) { ElMessage.error(apiErrorMessage(error)); }
  finally { moodleCategorySaving.value = false; }
}
async function deleteMoodleCategory(id: string) {
  try {
    await ElMessageBox.confirm(t('moodle.categoryDeleteConfirm'), t('moodle.categoryMapping'), { type: 'warning' });
    await http.delete(`/moodle-courses/category-mappings/${id}`);
    await loadMoodleCategories();
  } catch (error) { if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error)); }
}
defineExpose({ openMoodleCategories, openMoodleCourseExport, openMoodleLinkBatch });
</script>

<template>
  <el-dialog v-model="moodleCategoryDialog" :title="t('moodle.categoryMapping')" width="min(760px, 95vw)">
    <p>{{ t('moodle.categoryMappingHint') }}</p>
    <el-form label-position="top">
      <el-form-item :label="t('moodle.categoryCollege')"><el-select v-model="moodleCategoryForm.collegeId" filterable><el-option v-for="item in courseColleges" :key="item.id" :value="item.id" :label="item.name" /></el-select></el-form-item>
      <el-form-item :label="t('moodle.categoryTerm')"><el-select v-model="moodleCategoryForm.academicTermId" filterable><el-option v-for="item in terms" :key="item.id" :value="item.id" :label="academicTermLabel(item)" /></el-select></el-form-item>
      <el-form-item :label="t('moodle.categoryId')"><el-input-number v-model="moodleCategoryForm.moodleCategoryId" :min="1" :precision="0" /></el-form-item>
      <el-button type="primary" :loading="moodleCategorySaving" @click="saveMoodleCategory">{{ t('moodle.save') }}</el-button>
    </el-form>
    <el-table :data="moodleCategoryMappings">
      <el-table-column :label="t('moodle.categoryCollege')"><template #default="{ row }">{{ courseColleges.find(item => item.id === row.collegeId)?.name ?? row.collegeId }}</template></el-table-column>
      <el-table-column :label="t('moodle.categoryTerm')"><template #default="{ row }">{{ terms.find(item => item.id === row.academicTermId)?.name ?? row.academicTermId }}</template></el-table-column>
      <el-table-column prop="moodleCategoryId" :label="t('moodle.categoryId')" />
      <el-table-column :label="t('businessLabels.actions')"><template #default="{ row }"><el-button link type="danger" @click="deleteMoodleCategory(row.id)">{{ t('businessLabels.delete') }}</el-button></template></el-table-column>
    </el-table>
  </el-dialog>
  <el-dialog v-model="moodleCourseExportDialog" :title="t('moodle.courseExport')" width="560px" append-to-body>
    <p>{{ t('moodle.courseExportHint') }}</p>
    <el-form label-position="top">
      <el-form-item :label="t('moodle.batchLinkTerm')" required><el-select v-model="moodleCourseExportForm.academicTermId" filterable><el-option v-for="item in terms" :key="item.id" :label="academicTermLabel(item)" :value="item.id" /></el-select></el-form-item>
      <el-form-item :label="t('moodle.batchLinkCourse')" required><el-select v-model="moodleCourseExportForm.courseId" filterable><el-option v-for="item in manageableCourses" :key="item.id" :label="`${item.code} · ${item.name}`" :value="item.id" /></el-select></el-form-item>
      <el-form-item :label="t('teacherRoster.moodleCourseShortName')" required><el-input v-model="moodleCourseExportForm.courseShortName" maxlength="255" /></el-form-item>
      <el-checkbox v-model="moodleCourseExportForm.includeTeachers">{{ t('teacherRoster.moodleIncludeTeachers') }}</el-checkbox>
      <el-form-item v-if="moodleCourseExportForm.includeTeachers" :label="t('teacherRoster.moodleTeacherRole')" required><el-input v-model="moodleCourseExportForm.teacherRole" maxlength="100" /></el-form-item>
    </el-form>
    <template #footer><el-button @click="moodleCourseExportDialog = false">{{ t('moodle.cancel') }}</el-button><el-button type="primary" :loading="moodleCourseExportLoading" @click="exportMoodleCourseRoster">{{ t('moodle.courseExport') }}</el-button></template>
  </el-dialog>
  <el-dialog v-model="moodleLinkBatchDialog" :title="t('moodle.batchLink')" width="560px" append-to-body>
    <p>{{ t('moodle.batchLinkHint') }}</p>
    <el-form label-position="top">
      <el-form-item :label="t('moodle.batchLinkTerm')" required><el-select v-model="moodleLinkBatchForm.academicTermId" filterable><el-option v-for="item in terms" :key="item.id" :label="academicTermLabel(item)" :value="item.id" /></el-select></el-form-item>
      <el-form-item :label="t('moodle.batchLinkCourse')" required><el-select v-model="moodleLinkBatchForm.courseId" filterable><el-option v-for="item in manageableCourses" :key="item.id" :label="`${item.code} · ${item.name}`" :value="item.id" /></el-select></el-form-item>
      <el-form-item :label="t('moodle.batchLinkUrl')" required><el-input v-model="moodleLinkBatchForm.url" :placeholder="t('moodle.placeholder')" maxlength="2048" /></el-form-item>
    </el-form>
    <template #footer><el-button @click="moodleLinkBatchDialog = false">{{ t('moodle.cancel') }}</el-button><el-button type="primary" :loading="moodleLinkBatchSaving" @click="bindMoodleCourseBatch">{{ t('moodle.batchLinkReview') }}</el-button></template>
  </el-dialog>
</template>
