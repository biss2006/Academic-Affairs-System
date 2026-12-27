<script setup lang="ts">
import { computed, reactive, ref, toRefs } from "vue";
import { Plus } from "@element-plus/icons-vue";
import { useI18n } from "vue-i18n";
import http, { apiErrorMessage } from "../../../api/http";
import type { CourseGroup } from "../types/courseGroups";

const { t } = useI18n();
const props = defineProps<{
  courseGroups: CourseGroup[];
  courses: { id: string; code: string; name: string }[];
  loadCourseGroups: () => Promise<void>;
}>();
const { courseGroups } = toRefs(props);
const courseGroupForm = reactive({ code: "", name: "", description: "" });
const courseGroupCourseForm = reactive<{ courseId?: string; recommendedSemester: number }>({ recommendedSemester: 1 });
const courseGroupDialog = ref(false);
const activeCourseGroupId = ref("");
const activeCourseGroup = computed(
  () =>
    courseGroups.value.find(
      (group) => group.id === activeCourseGroupId.value,
    ) ?? null,
);
function openCourseGroups() {
  courseGroupDialog.value = true;
  openCourseGroup(activeCourseGroupId.value || undefined);
}

function openCourseGroup(id?: string) {
  activeCourseGroupId.value = id ?? "";
  const group = courseGroups.value.find((item) => item.id === id);
  Object.assign(courseGroupForm, {
    code: group?.code ?? "",
    name: group?.name ?? "",
    description: group?.description ?? "",
  });
  Object.assign(courseGroupCourseForm, {
    courseId: undefined,
    recommendedSemester: 1,
  });
}

async function saveCourseGroup() {
  if (!courseGroupForm.code?.trim() || !courseGroupForm.name?.trim()) {
    ElMessage.warning(t("curriculumScript.enterTheCourseGroupCodeAndName"));
    return;
  }
  try {
    if (activeCourseGroupId.value) {
      await http.put(
        `/course-groups/${activeCourseGroupId.value}`,
        courseGroupForm,
      );
    } else {
      const { data } = await http.post("/course-groups", courseGroupForm);
      activeCourseGroupId.value = data.id;
    }
    await props.loadCourseGroups();
    openCourseGroup(activeCourseGroupId.value);
    ElMessage.success(t("curriculumScript.courseGroupSaved"));
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function deleteCourseGroup() {
  if (!activeCourseGroup.value) return;
  try {
    await ElMessageBox.confirm(
      t("curriculumScript.deleteGroup", { name: activeCourseGroup.value.name }),
      t("curriculumScript.deleteCourseGroup"),
      { type: "warning" },
    );
    await http.delete(`/course-groups/${activeCourseGroupId.value}`);
    await props.loadCourseGroups();
    openCourseGroup();
  } catch (error) {
    if (error !== "cancel" && error !== "close")
      ElMessage.error(apiErrorMessage(error));
  }
}

async function addCourseToGroup() {
  if (!activeCourseGroupId.value || !courseGroupCourseForm.courseId) return;
  try {
    await http.post(
      `/course-groups/${activeCourseGroupId.value}/courses`,
      courseGroupCourseForm,
    );
    await props.loadCourseGroups();
    openCourseGroup(activeCourseGroupId.value);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

async function updateCourseGroupCourseSemester(courseId: string, recommendedSemester: number | undefined) {
  try {
    await http.put(
      `/course-groups/${activeCourseGroupId.value}/courses/${courseId}`,
      { recommendedSemester },
    );
    await props.loadCourseGroups();
    ElMessage.success(t("curriculumScript.recommendedTermUpdated"));
  } catch (error) {
    await props.loadCourseGroups();
    openCourseGroup(activeCourseGroupId.value);
    ElMessage.error(apiErrorMessage(error));
  }
}

async function removeCourseFromGroup(courseId: string) {
  try {
    await http.delete(
      `/course-groups/${activeCourseGroupId.value}/courses/${courseId}`,
    );
    await props.loadCourseGroups();
    openCourseGroup(activeCourseGroupId.value);
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  }
}

defineExpose({ openCourseGroups });
</script>

<template>
  <el-dialog
    v-model="courseGroupDialog"
    :title="t('batchBusiness.sharedCourseGroups')"
    width="920px"
  >
    <div class="course-group-manager">
      <aside>
        <el-button type="primary" :icon="Plus" @click="openCourseGroup()">{{
          t("curriculumTemplate.newCourseGroup")
        }}</el-button>
        <button
          v-for="group in courseGroups"
          :key="group.id"
          type="button"
          :class="{ active: activeCourseGroupId === group.id }"
          @click="openCourseGroup(group.id)"
        >
          <span>{{ group.code }}</span><b>{{ group.name }}</b
          ><small
            >{{ group.courseCount }} {{ t("courses.coursesUnit") }}</small
          >
        </button>
      </aside>
      <main>
        <el-form label-position="top">
          <div class="form-grid">
            <el-form-item :label="t('batchBusiness.courseGroupCode')" required
              ><el-input v-model="courseGroupForm.code"
            /></el-form-item>
            <el-form-item :label="t('batchBusiness.courseGroupName')" required
              ><el-input v-model="courseGroupForm.name"
            /></el-form-item>
          </div>
          <el-form-item :label="t('businessLabels.description')"
            ><el-input
              v-model="courseGroupForm.description"
              type="textarea"
              :rows="2"
          /></el-form-item>
        </el-form>
        <div class="course-group-actions">
          <el-button type="primary" @click="saveCourseGroup">{{
            t("curriculumTemplate.saveCourseGroup")
          }}</el-button
          ><el-button
            v-if="activeCourseGroup"
            type="danger"
            plain
            @click="deleteCourseGroup"
            >{{ t("businessLabels.delete") }}</el-button
          >
        </div>
        <div v-if="activeCourseGroup" class="course-group-add">
          <b>{{
            t(
              "curriculumTemplate.groupCoursesSetRecommendedSemesterWhenAddingItCanBeEditedInTheTable",
            )
          }}</b>
          <el-select
            v-model="courseGroupCourseForm.courseId"
            filterable
            :placeholder="t('batchBusiness.selectACourseToAddToTheGroup')"
            ><el-option
              v-for="course in courses"
              :key="course.id"
              :label="`${course.code} · ${course.name}`"
              :value="course.id"
          /></el-select>
          <el-input-number
            v-model="courseGroupCourseForm.recommendedSemester"
            :min="1"
            :max="20"
            :placeholder="t('studentCurriculum.recommendedTerm')"
            :aria-label="t('batchBusiness.recommendedSemester')"
          />
          <el-button type="primary" @click="addCourseToGroup">{{
            t("curriculumTemplate.add")
          }}</el-button>
        </div>
        <el-table v-if="activeCourseGroup" :data="activeCourseGroup.courses">
          <el-table-column
            prop="courseCode"
            :label="t('courses.code')"
            width="120"
          />
          <el-table-column
            prop="courseName"
            :label="t('businessLabels.courseName')"
          />
          <el-table-column
            prop="credits"
            :label="t('businessLabels.credits')"
            width="80"
          />
          <el-table-column
            :label="t('studentCurriculum.recommendedTerm')"
            width="150"
            ><template #default="{ row }"
              ><el-input-number
                :model-value="row.recommendedSemester"
                :min="1"
                :max="20"
                size="small"
                @change="updateCourseGroupCourseSemester(row.courseId, $event)" /></template
          ></el-table-column>
          <el-table-column :label="t('businessLabels.actions')" width="80"
            ><template #default="{ row }"
              ><el-button
                link
                type="danger"
                @click="removeCourseFromGroup(row.courseId)"
                >{{ t("businessLabels.remove") }}</el-button
              ></template
            ></el-table-column
          >
        </el-table>
      </main>
    </div>
  </el-dialog>
</template>
