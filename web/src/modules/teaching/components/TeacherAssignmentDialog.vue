<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import http, { apiErrorMessage } from '../../../api/http'
import { type AcademicTermLike, academicTermLabel, academicTermOptionClass, defaultAcademicTermId } from '../../../utils/academicTerms'
const { t } = useI18n()

const props = defineProps<{
  terms: AcademicTermLike[]
  academicTermId?: string
  courses: { id: string; code: string; name: string; collegeName: string; credits: number }[]
  teachers: { id: string; teacherNumber: string; name: string; collegeName: string; title?: string }[]
}>()
const emit = defineEmits<{ assigned: [] }>()
const assignmentDialog = ref(false)
const saving = ref(false)
const assignmentForm = reactive<{
  academicTermId?: string
  teacherId?: string
  courseId?: string
  comment: string
}>({ comment: '' })

function open() {
  Object.assign(assignmentForm, {
    academicTermId: props.academicTermId ??
      defaultAcademicTermId(props.terms),
    teacherId: undefined,
    courseId: undefined,
    comment: '',
  })
  assignmentDialog.value = true
}

async function assignTeacher() {
  if (saving.value) return
  if (!assignmentForm.academicTermId ||
      !assignmentForm.teacherId ||
      !assignmentForm.courseId) {
    ElMessage.warning(t('teachingPreferences.messages.selectAll'))
    return
  }
  saving.value = true
  try {
    await http.post('/teacher-course-applications/assign', assignmentForm)
    assignmentDialog.value = false
    ElMessage.success(t('teachingPreferences.messages.assigned'))
    emit('assigned')
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}

defineExpose({ open })
</script>

<template>
  <el-dialog v-model="assignmentDialog" :title="t('teachingPreferences.assignmentTitle')" width="640px">
    <el-alert
      :title="t('teachingPreferences.assignmentHint')"
      type="info"
      :closable="false"
      show-icon
    />
    <el-form label-position="top" style="margin-top: 18px">
      <el-form-item :label="t('teachingPreferences.term')" required>
        <el-select v-model="assignmentForm.academicTermId" style="width: 100%">
          <el-option v-for="item in terms" :key="item.id" :label="academicTermLabel(item)" :value="item.id" :class="academicTermOptionClass(item)" />
        </el-select>
      </el-form-item>
      <div class="form-grid">
        <el-form-item :label="t('teachingPreferences.teacher')" required>
          <el-select
            v-model="assignmentForm.teacherId"
            filterable
            style="width: 100%"
            :placeholder="t('teachingPreferences.teacherPlaceholder')"
          >
            <el-option
              v-for="item in teachers"
              :key="item.id"
              :label="`${item.teacherNumber} · ${item.name}`"
              :value="item.id"
            >
              <span>{{ item.teacherNumber }} · {{ item.name }}</span>
              <small class="option-hint">{{ item.collegeName }}{{ item.title ? ` · ${item.title}` : '' }}</small>
            </el-option>
          </el-select>
        </el-form-item>
        <el-form-item :label="t('teachingPreferences.courseLabel')" required>
          <el-select
            v-model="assignmentForm.courseId"
            filterable
            style="width: 100%"
            :placeholder="t('teachingPreferences.coursePlaceholder')"
          >
            <el-option
              v-for="item in courses"
              :key="item.id"
              :label="`${item.code} · ${item.name}`"
              :value="item.id"
            >
              <span>{{ item.code }} · {{ item.name }}</span>
              <small class="option-hint">{{ item.collegeName }} · {{ t('teachingPreferences.credits', { count: item.credits }) }}</small>
            </el-option>
          </el-select>
        </el-form-item>
      </div>
      <el-form-item :label="t('teachingPreferences.assignmentComment')">
        <el-input
          v-model="assignmentForm.comment"
          type="textarea"
          :rows="3"
          maxlength="500"
          show-word-limit
          :placeholder="t('teachingPreferences.assignmentPlaceholder')"
        />
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="assignmentDialog = false">{{ t('teachingPreferences.cancel') }}</el-button><el-button type="primary" :loading="saving" @click="assignTeacher">{{ t('teachingPreferences.confirmAssign') }}</el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.option-hint {
  float: right;
  margin-left: 20px;
  color: #8a93a5;
  font-size: 11px;
}
</style>
