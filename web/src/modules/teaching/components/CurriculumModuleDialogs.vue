<script setup lang="ts">
import { useI18n } from "vue-i18n";
import type { CourseGroup } from "../types/courseGroups";
import { computed, reactive, ref } from "vue";
import http, { apiErrorMessage } from "../../../api/http";

const { t } = useI18n();
const props = defineProps<{
  planId: string;
  moduleCount: number;
  schoolingYears: number;
  courses: { id: string; code: string; name: string; categoryName?: string }[];
  courseGroups: CourseGroup[];
  courseTypeLabels: Record<string, string>;
  confirmPublishedChange: (action: string) => Promise<boolean>;
}>();
const emit = defineEmits<{ saved: [id: string] }>();
const moduleDialog = ref(false);
const courseDialog = ref(false);
const courseGroupImportDialog = ref(false);
const editingModuleId = ref("");
const editingCourseId = ref("");
const activeModuleId = ref("");
const moduleForm = reactive<Record<string, any>>({});
const courseForm = reactive<Record<string, any>>({});
const courseGroupImportForm = reactive<Record<string, any>>({});
const importingCourseGroup = computed(
  () =>
    props.courseGroups.find(
      (group) => group.id === courseGroupImportForm.courseGroupId,
    ) ?? null,
);
function openCourseGroupImport(moduleId: string) {
  activeModuleId.value = moduleId;
  Object.assign(courseGroupImportForm, {
    courseGroupId: props.courseGroups[0]?.id,
    type: "Elective",
    notes: "",
  });
  courseGroupImportDialog.value = true;
}

async function importCourseGroup() {
  if (!courseGroupImportForm.courseGroupId) {
    ElMessage.warning(t("curriculumScript.selectACourseGroup"));
    return;
  }
  if (!(await props.confirmPublishedChange(t("curriculumScript.courseGroupImport"))))
    return;
  try {
    await http.post(
      `/curriculum-plans/${props.planId}/modules/${activeModuleId.value}/course-groups/${courseGroupImportForm.courseGroupId}`,
      courseGroupImportForm,
    );
    courseGroupImportDialog.value = false;
    emit("saved", props.planId);
    ElMessage.success(
      t(
        "curriculumScript.courseGroupImportedUsingTheRecommendedTermsOfItsCourses",
      ),
    );
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function openModule(module?: any) {
  editingModuleId.value = module?.id ?? "";
  Object.assign(moduleForm, {
    code: module?.code ?? "",
    name: module?.name ?? "",
    requiredCredits: module?.requiredCredits ?? 0,
    sortOrder: module?.sortOrder ?? (props.moduleCount + 1) * 10,
  });
  moduleDialog.value = true;
}

async function saveModule() {
  if (!moduleForm.code?.trim() || !moduleForm.name?.trim()) {
    ElMessage.warning(t("curriculumScript.enterTheModuleCodeAndName"));
    return;
  }
  if (!(await props.confirmPublishedChange(t("curriculumScript.courseModule"))))
    return;
  try {
    const base = `/curriculum-plans/${props.planId}/modules`;
    if (editingModuleId.value)
      await http.put(`${base}/${editingModuleId.value}`, moduleForm);
    else await http.post(base, moduleForm);
    moduleDialog.value = false;
    emit("saved", props.planId);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

function openCourse(moduleId: string, item?: any) {
  activeModuleId.value = moduleId;
  editingCourseId.value = item?.id ?? "";
  Object.assign(courseForm, {
    courseId: item?.courseId,
    recommendedSemester: item?.recommendedSemester ?? 1,
    type: item?.type ?? "Required",
    notes: item?.notes ?? "",
  });
  courseDialog.value = true;
}

async function saveCourse() {
  if (!courseForm.courseId) {
    ElMessage.warning(t("curriculumScript.selectACourse"));
    return;
  }
  if (!(await props.confirmPublishedChange(t("curriculumScript.curriculumCourse"))))
    return;
  try {
    const base = `/curriculum-plans/${props.planId}/modules/${activeModuleId.value}/courses`;
    if (editingCourseId.value)
      await http.put(`${base}/${editingCourseId.value}`, courseForm);
    else await http.post(base, courseForm);
    courseDialog.value = false;
    emit("saved", props.planId);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

defineExpose({ openModule, openCourse, openCourseGroupImport });
</script>

<template>
  <el-dialog
    v-model="moduleDialog"
    :title="
      editingModuleId
        ? t('curriculumTemplate.editCourseModule')
        : t('curriculumTemplate.addCourseModule')
    "
    width="520px"
  >
    <el-form label-position="top">
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.moduleCode')" required
          ><el-input v-model="moduleForm.code"
        /></el-form-item>
        <el-form-item :label="t('courses.sortOrder')"
          ><el-input-number v-model="moduleForm.sortOrder" :min="0"
        /></el-form-item>
      </div>
      <el-form-item :label="t('batchBusiness.moduleName')" required
        ><el-input v-model="moduleForm.name"
      /></el-form-item>
      <el-form-item :label="t('batchBusiness.minimumCreditsRequired')">
        <el-input-number
          v-model="moduleForm.requiredCredits"
          :min="0"
          :precision="1"
          :step="0.5"
        />
        <span class="form-help">{{
          t(
            "curriculumTemplate.forGroupsSuchAsPhysicalEducationOrEnglishEnterTheCreditsStudentsMustCompleteWithinTheGroup",
          )
        }}</span>
      </el-form-item>
    </el-form>
    <template #footer
      ><el-button @click="moduleDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="saveModule">{{
        t("businessLabels.save")
      }}</el-button></template
    >
  </el-dialog>

  <el-dialog
    v-model="courseDialog"
    :title="
      editingCourseId
        ? t('curriculumTemplate.editPlanCourse')
        : t('curriculumTemplate.addPlanCourse')
    "
    width="560px"
  >
    <el-form label-position="top">
      <el-form-item :label="t('businessLabels.course')" required>
        <el-select v-model="courseForm.courseId" filterable>
          <el-option
            v-for="item in courses"
            :key="item.id"
            :label="`${item.code} · ${item.name}${item.categoryName ? ` · ${item.categoryName}` : ''}`"
            :value="item.id"
          />
        </el-select>
      </el-form-item>
      <div class="form-grid">
        <el-form-item :label="t('batchBusiness.completionRule')"
          ><el-select v-model="courseForm.type"
            ><el-option
              v-for="(label, value) in courseTypeLabels"
              :key="value"
              :label="label"
              :value="value" /></el-select
        ></el-form-item>
        <el-form-item :label="t('studentCurriculum.recommendedTerm')"
          ><el-input-number
            v-model="courseForm.recommendedSemester"
            :min="1"
            :max="schoolingYears * 2"
        /></el-form-item>
      </div>
      <el-form-item :label="t('businessLabels.notes')"
        ><el-input v-model="courseForm.notes" type="textarea" :rows="2"
      /></el-form-item>
      <div class="course-rule-help">
        <b>{{ t("studentCurriculum.types.Required") }}</b><span>{{
          t("curriculumTemplate.thisCourseMustBePassed")
        }}</span>
        <b>{{ t("studentCurriculum.types.Elective") }}</b><span>{{
          t(
            "curriculumTemplate.optionsSuchAsFootballBasketballAndEnglishLevelsCountTowardTheModuleSMinimumCredits",
          )
        }}</span>
      </div>
    </el-form>
    <template #footer
      ><el-button @click="courseDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="saveCourse">{{
        t("businessLabels.save")
      }}</el-button></template
    >
  </el-dialog>

  <el-dialog
    v-model="courseGroupImportDialog"
    :title="t('batchBusiness.addCoursesFromACourseGroup')"
    width="560px"
  >
    <el-alert
      type="info"
      :closable="false"
      show-icon
      :title="
        t(
          'curriculumTemplate.coursesAreCopiedUsingTheGroupSRecommendedSemestersCompletionRulesAndNotesCanBeAdjustedWithoutChangingTheSharedGroup',
        )
      "
    />
    <el-form label-position="top">
      <el-form-item :label="t('batchBusiness.courseGroup')" required>
        <el-select v-model="courseGroupImportForm.courseGroupId" filterable>
          <el-option
            v-for="group in courseGroups"
            :key="group.id"
            :label="
              t('curriculumTemplate.codeNameCountCourses', {
                code: group.code,
                name: group.name,
                count: group.courseCount,
              })
            "
            :value="group.id"
          />
        </el-select>
      </el-form-item>
      <p v-if="importingCourseGroup" class="form-help">
        {{
          t("curriculumTemplate.willImportCourses", {
            courses: importingCourseGroup.courses
              .map((course) => course.courseName)
              .join(t("academicPlanning.separator")),
          })
        }}
      </p>
      <el-form-item :label="t('batchBusiness.completionRule')"
        ><el-select v-model="courseGroupImportForm.type"
          ><el-option
            v-for="(label, value) in courseTypeLabels"
            :key="value"
            :label="label"
            :value="value" /></el-select
      ></el-form-item>
      <el-form-item :label="t('batchBusiness.sharedNotes')"
        ><el-input
          v-model="courseGroupImportForm.notes"
          type="textarea"
          :rows="2"
      /></el-form-item>
    </el-form>
    <template #footer
      ><el-button @click="courseGroupImportDialog = false">{{
        t("businessLabels.cancel")
      }}</el-button
      ><el-button type="primary" @click="importCourseGroup">{{
        t("curriculumTemplate.importCourseGroup")
      }}</el-button></template
    >
  </el-dialog>
</template>
