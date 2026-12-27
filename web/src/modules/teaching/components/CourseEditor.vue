<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'

interface Option { id: string; name: string }

const props = defineProps<{
  categories: (Option & { isEnabled: boolean })[]
  courseOptions: (Option & { code: string })[]
  formColleges: Option[]
  scopedCollegeId?: string
  isCollegeAdmin: boolean
  collegeNatureLabels: Record<string, string>
  assessmentLabels: Record<string, string>
  gradeEvaluationLabels: Record<string, string>
}>()
const emit = defineEmits<{ saved: [] }>()
const { t } = useI18n()
const saving = ref(false)
const dialogVisible = ref(false)
const editingId = ref('')
const prerequisiteOptions = computed(() =>
  props.courseOptions.filter((item) => item.id !== editingId.value),
)

function defaults() {
  return {
    code: '',
    name: '',
    englishName: '',
    collegeId: props.scopedCollegeId,
    courseCategoryId: props.categories.find((item) => item.isEnabled)?.id,
    credits: 2,
    totalHours: 32,
    lectureHours: 24,
    practiceHours: 8,
    nature: props.isCollegeAdmin ? 'MajorRequired' : 'GeneralRequired',
    assessmentMethod: 'Examination',
    gradeEvaluationMethod: 'Percentage',
    description: '',
    prerequisiteCourseIds: new Array<string>(),
    isEnabled: true,
    sortOrder: 0,
  }
}

const form = ref(defaults())
function open(row?: ReturnType<typeof defaults> & { id: string }) {
  editingId.value = row?.id ?? ''
  form.value = { ...defaults(), ...row, prerequisiteCourseIds: [...(row?.prerequisiteCourseIds ?? [])] }
  dialogVisible.value = true
}

async function save() {
  if (saving.value) return
  const draft = form.value
  if (!draft.code?.trim() || !draft.name?.trim() ||
      !draft.collegeId || !draft.courseCategoryId) {
    ElMessage.warning(t('courses.requiredFields'))
    return
  }
  if (draft.lectureHours + draft.practiceHours > draft.totalHours) {
    ElMessage.warning(t('courses.hoursInvalid'))
    return
  }
  saving.value = true
  try {
    if (editingId.value) await http.put(`/courses/${editingId.value}`, draft)
    else await http.post('/courses', draft)
    ElMessage.success(editingId.value ? t('courses.updated') : t('courses.created'))
    dialogVisible.value = false
    emit('saved')
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}

defineExpose({ open })
</script>

<template>
  <el-dialog v-model="dialogVisible" :title="t(editingId ? 'courses.editTitle' : 'courses.addTitle')" width="660px">
    <el-form label-position="top" class="entity-form">
      <div class="form-grid">
        <el-form-item :label="t('courses.code')" required><el-input v-model="form.code" :placeholder="t('courses.uniqueCode')" /></el-form-item>
        <el-form-item :label="t('businessLabels.courseName')" required><el-input v-model="form.name" /></el-form-item>
      </div>
      <el-form-item :label="t('courses.englishName')"><el-input v-model="form.englishName" /></el-form-item>
      <div class="form-grid">
        <el-form-item :label="t('courses.college')" required>
          <el-select v-model="form.collegeId">
            <el-option v-for="item in formColleges" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('courses.category')" required>
          <el-select v-model="form.courseCategoryId" filterable>
            <el-option
              v-for="item in categories.filter((category) => category.isEnabled)"
              :key="item.id"
              :label="item.name"
              :value="item.id"
            />
          </el-select>
        </el-form-item>
      </div>
      <div class="form-grid">
        <el-form-item :label="t('courses.courseNature')">
          <el-select v-model="form.nature">
            <el-option v-for="(label, value) in collegeNatureLabels" :key="value" :label="label" :value="value" />
          </el-select>
        </el-form-item>
        <div class="taxonomy-note">
          <b>{{ t('courses.twoDimensions') }}</b>
          <span>{{ t('courses.categoryHint') }}</span>
        </div>
      </div>
      <div class="form-grid three">
        <el-form-item :label="t('businessLabels.credits')"><el-input-number v-model="form.credits" :min="0.1" :max="99" :step="0.5" /></el-form-item>
        <el-form-item :label="t('courses.totalHours')"><el-input-number v-model="form.totalHours" :min="1" /></el-form-item>
        <el-form-item :label="t('courses.assessmentMethod')">
          <el-select v-model="form.assessmentMethod">
            <el-option v-for="(label, value) in assessmentLabels" :key="value" :label="label" :value="value" />
          </el-select>
        </el-form-item>
      </div>
      <div class="form-grid">
        <el-form-item :label="t('courses.lectureHours')"><el-input-number v-model="form.lectureHours" :min="0" /></el-form-item>
        <el-form-item :label="t('courses.practiceHours')"><el-input-number v-model="form.practiceHours" :min="0" /></el-form-item>
      </div>
      <el-form-item :label="t('courses.gradeMethod')">
        <el-select v-model="form.gradeEvaluationMethod">
          <el-option v-for="(label, value) in gradeEvaluationLabels" :key="value" :label="label" :value="value" />
        </el-select>
        <span class="field-hint">{{ t('courses.gpaHint') }}</span>
      </el-form-item>
      <el-form-item :label="t('courses.prerequisites')">
        <el-select
          v-model="form.prerequisiteCourseIds"
          multiple
          filterable
          collapse-tags
          collapse-tags-tooltip
          :placeholder="t('courses.selectPrerequisites')"
        >
          <el-option
            v-for="item in prerequisiteOptions"
            :key="item.id"
            :label="`${item.code} · ${item.name}`"
            :value="item.id"
          />
        </el-select>
        <span class="field-hint">{{ t('courses.prerequisitesHint') }}</span>
      </el-form-item>
      <el-form-item :label="t('courses.courseDescription')"><el-input v-model="form.description" type="textarea" :rows="3" /></el-form-item>
      <div class="form-grid compact">
        <el-form-item :label="t('courses.sortOrder')"><el-input-number v-model="form.sortOrder" :min="0" /></el-form-item>
        <el-form-item :label="t('businessLabels.status')"><el-switch v-model="form.isEnabled" :active-text="t('businessLabels.enabled')" :inactive-text="t('courses.disabled')" /></el-form-item>
      </div>
    </el-form>
    <template #footer>
      <el-button @click="dialogVisible = false">{{ t('businessLabels.cancel') }}</el-button>
      <el-button type="primary" :loading="saving" @click="save">{{ t('courses.save') }}</el-button>
    </template>
  </el-dialog>
</template>
