<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { Check, EditPen, HomeFilled, Refresh } from '@element-plus/icons-vue'
import http, { apiErrorMessage } from '../api/http'
import NativePlaceCascader from '../components/NativePlaceCascader.vue'
import ChinesePostalCodeInput from '../components/ChinesePostalCodeInput.vue'
import StudentIdentityChangePanel from '../components/StudentIdentityChangePanel.vue'
import { ethnicityOptions, isChineseNationality, nationalityOptions, politicalStatusOptions } from '../data/studentIdentityOptions'

const loading = ref(true)
const { t } = useI18n()
const saving = ref(false)
const editing = ref(false)
const identityChanges = ref<InstanceType<typeof StudentIdentityChangePanel> | null>(null)
const profile = reactive<Record<string, any>>({})
const form = reactive<Record<string, any>>({})

const genderLabel = (value: string) => t(`studentProfile.genders.${value}`)
const statusLabel = (value: string) => t(`studentProfile.statuses.${value}`)
const specialTagOptions = [
  '肢体残疾', '行动不便', '轮椅使用者', '视力障碍', '听力障碍',
  '言语障碍', '学习支持', '健康关注',
]
const specialTagLabel = (value: string) => t(`studentProfile.specialTags.${specialTagOptions.indexOf(value)}`)

const editableFields = [
  'gender', 'dateOfBirth', 'englishName', 'idCardNumber', 'nationality',
  'ethnicity', 'politicalStatus', 'nativePlace', 'householdAddress',
  'currentAddress', 'postalCode', 'phone', 'email', 'qq', 'weChat',
  'emergencyContactName', 'emergencyContactRelationship',
  'emergencyContactPhone', 'specialTags', 'specialNeeds', 'biography',
]

function splitSpecialTags(value: unknown) {
  return typeof value === 'string'
    ? value.split(/[,，;；、]/).map((item) => item.trim()).filter(Boolean)
    : []
}

function copyToForm() {
  for (const key of editableFields) {
    form[key] = key === 'specialTags'
      ? splitSpecialTags(profile[key])
      : (profile[key] ?? '')
  }
}

const isChinese = () => isChineseNationality(form.nationality)

function clearChinaOnlyFields() {
  if (!form.nationality || isChineseNationality(form.nationality)) return
  form.ethnicity = ''
  form.politicalStatus = ''
  form.nativePlace = ''
}

async function load() {
  loading.value = true
  try {
    Object.assign(profile, (await http.get('/student/profile')).data)
    copyToForm()
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    loading.value = false
  }
}

async function refresh() {
  await Promise.all([load(), identityChanges.value?.load()])
}

function startEdit() {
  copyToForm()
  editing.value = true
}

function cancelEdit() {
  copyToForm()
  editing.value = false
}

async function save() {
  saving.value = true
  try {
    const { data } = await http.put('/student/profile', {
      ...form,
      dateOfBirth: form.dateOfBirth || null,
      email: form.email?.trim() || null,
      specialTags: (form.specialTags ?? []).join('，'),
    })
    ElMessage.success(t(data.approvalSubmitted ? 'studentProfile.approvalSubmitted' : 'studentProfile.saved'))
    editing.value = false
    await Promise.all([load(), data.approvalSubmitted ? identityChanges.value?.load() : undefined])
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}

onMounted(load)
</script>

<template>
  <div class="profile-page" v-loading="loading">
    <section class="profile-hero workspace-hero">
      <div>
        <span>STUDENT PROFILE</span>
        <h2>{{ t('studentProfile.title') }}</h2>
        <p>{{ t('studentProfile.description') }}</p>
      </div>
      <div class="profile-actions">
        <el-button :icon="Refresh" @click="refresh">{{ t('studentProfile.refresh') }}</el-button>
        <el-button v-if="!editing" type="primary" :icon="EditPen" @click="startEdit">{{ t('studentProfile.edit') }}</el-button>
        <template v-else>
          <el-button @click="cancelEdit">{{ t('studentProfile.cancel') }}</el-button>
          <el-button type="primary" :icon="Check" :loading="saving" @click="save">{{ t('studentProfile.save') }}</el-button>
        </template>
      </div>
    </section>

    <el-alert
      :title="t('studentProfile.visibilityNotice')"
      type="info"
      :closable="false"
      show-icon
    />

    <section class="identity-strip">
      <div><span>{{ t('studentProfile.studentNumber') }}</span><b>{{ profile.studentNumber }}</b><small>{{ t('studentProfile.readonly') }}</small></div>
      <div><span>{{ t('studentProfile.name') }}</span><b>{{ profile.name }}</b><small>{{ t('studentProfile.readonly') }}</small></div>
      <div><span>{{ t('studentProfile.collegeMajor') }}</span><b>{{ profile.collegeName }}</b><small>{{ profile.majorName }}</small></div>
      <div><span>{{ t('studentProfile.classStatus') }}</span><b>{{ profile.className }}</b><small>{{ statusLabel(profile.status) }} · {{ t('studentProfile.grade', { year: profile.enrollmentYear }) }}</small></div>
    </section>

    <section class="dormitory-card">
      <div class="dormitory-icon"><el-icon><HomeFilled /></el-icon></div>
      <div class="dormitory-heading"><span>{{ t('studentProfile.dormitory') }}</span><b v-if="profile.dormitory">{{ profile.dormitory.buildingName }} · {{ profile.dormitory.roomNumber }}</b><b v-else>{{ t('studentProfile.noDormitory') }}</b><small>{{ t('studentProfile.dormitoryNotice') }}</small></div>
      <template v-if="profile.dormitory">
        <div><span>{{ t('studentProfile.bed') }}</span><b>{{ profile.dormitory.bedNumber || t('studentProfile.unset') }}</b></div>
        <div><span>{{ t('studentProfile.capacity') }}</span><b>{{ t('studentProfile.people', { count: profile.dormitory.capacity }) }}</b></div>
        <div><span>{{ t('studentProfile.occupants') }}</span><b>{{ t('studentProfile.people', { count: profile.dormitory.occupantCount }) }}</b></div>
      </template>
    </section>

    <StudentIdentityChangePanel ref="identityChanges" />
    <el-form :model="form" label-position="top" class="profile-form" :disabled="!editing">
      <article class="profile-card surface-card">
        <header><span>01</span><div><h3>{{ t('studentProfile.identity') }}</h3><p>{{ t('studentProfile.identityHint') }}</p></div></header>
        <div class="form-grid">
          <el-form-item :label="t('studentProfile.englishName')"><el-input v-model="form.englishName" maxlength="100" /></el-form-item>
          <el-form-item :label="t('studentProfile.gender')"><el-select v-model="form.gender"><el-option v-for="value in ['Unknown', 'Male', 'Female']" :key="value" :label="genderLabel(value)" :value="value" /></el-select></el-form-item>
          <el-form-item :label="t('studentProfile.birthDate')"><el-date-picker v-model="form.dateOfBirth" value-format="YYYY-MM-DD" /></el-form-item>
          <el-form-item :label="t('studentProfile.idNumber')"><el-input v-model="form.idCardNumber" maxlength="30" /></el-form-item>
          <el-form-item :label="t('studentProfile.nationality')"><el-select v-model="form.nationality" filterable :placeholder="t('studentProfile.selectNationality')" @change="clearChinaOnlyFields"><el-option v-for="option in nationalityOptions" :key="option" :label="option" :value="option" /></el-select></el-form-item>
          <el-form-item :label="t('studentProfile.ethnicity')"><el-select v-model="form.ethnicity" filterable clearable :disabled="!editing || !isChinese()" :placeholder="t('studentProfile.selectEthnicity')"><el-option v-for="option in ethnicityOptions" :key="option" :label="option" :value="option" /></el-select></el-form-item>
          <el-form-item :label="t('studentProfile.politicalStatus')"><el-select v-model="form.politicalStatus" filterable clearable :disabled="!editing || !isChinese()" :placeholder="t('studentProfile.selectPoliticalStatus')"><el-option v-for="option in politicalStatusOptions" :key="option" :label="option" :value="option" /></el-select></el-form-item>
          <el-form-item :label="t('studentProfile.nativePlace')" class="span-2"><NativePlaceCascader v-model="form.nativePlace" :disabled="!editing || !isChinese()" /></el-form-item>
        </div>
      </article>

      <article class="profile-card surface-card">
        <header><span>02</span><div><h3>{{ t('studentProfile.contact') }}</h3><p>{{ t('studentProfile.contactHint') }}</p></div></header>
        <div class="form-grid">
          <el-form-item :label="t('studentProfile.phone')"><el-input v-model="form.phone" maxlength="30" /></el-form-item>
          <el-form-item :label="t('studentProfile.email')"><el-input v-model="form.email" maxlength="100" /></el-form-item>
          <el-form-item :label="t('studentProfile.weChat')"><el-input v-model="form.weChat" maxlength="60" /></el-form-item>
          <el-form-item label="QQ"><el-input v-model="form.qq" maxlength="30" /></el-form-item>
          <el-form-item :label="t('studentProfile.postalCode')"><ChinesePostalCodeInput v-model="form.postalCode" v-model:native-place="form.nativePlace" :linked="isChinese()" :disabled="!editing" /></el-form-item>
          <el-form-item :label="t('studentProfile.householdAddress')" class="span-2"><el-input v-model="form.householdAddress" maxlength="300" /></el-form-item>
          <el-form-item :label="t('studentProfile.currentAddress')" class="span-2"><el-input v-model="form.currentAddress" maxlength="300" /></el-form-item>
        </div>
      </article>

      <article class="profile-card surface-card attention-card">
        <header><span>03</span><div><h3>{{ t('studentProfile.emergency') }}</h3><p>{{ t('studentProfile.emergencyHint') }}</p></div></header>
        <el-alert :title="t('studentProfile.specialReviewHint')" type="info" :closable="false" show-icon />
        <div class="form-grid">
          <el-form-item :label="t('studentProfile.emergencyContact')"><el-input v-model="form.emergencyContactName" maxlength="50" /></el-form-item>
          <el-form-item :label="t('studentProfile.relationship')"><el-input v-model="form.emergencyContactRelationship" maxlength="30" /></el-form-item>
          <el-form-item :label="t('studentProfile.emergencyPhone')"><el-input v-model="form.emergencyContactPhone" maxlength="30" /></el-form-item>
          <el-form-item :label="t('studentProfile.specialTag')">
            <el-select v-model="form.specialTags" multiple filterable :disabled="!editing" :placeholder="t('studentProfile.selectSpecialTag')">
              <el-option v-for="tag in specialTagOptions" :key="tag" :label="specialTagLabel(tag)" :value="tag" />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('studentProfile.specialNeeds')" class="span-2"><el-input v-model="form.specialNeeds" type="textarea" :rows="4" maxlength="1000" show-word-limit :placeholder="t('studentProfile.specialNeedsPlaceholder')" /></el-form-item>
          <el-form-item :label="t('studentProfile.biography')" class="span-2"><el-input v-model="form.biography" type="textarea" :rows="4" maxlength="1000" show-word-limit /></el-form-item>
        </div>
      </article>
    </el-form>
  </div>
</template>

<style scoped>
.profile-page { display: grid; gap: 18px; }
.profile-hero > div:first-child > span { color: #8ee4d8; font-size: 11px; font-weight: 800; letter-spacing: .1em; }
.profile-actions { display: flex; flex-wrap: wrap; justify-content: flex-end; gap: 8px; }
.profile-actions .el-button + .el-button { margin-left: 0; }
.identity-strip { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); border: 1px solid var(--line); background: white; }
.identity-strip > div { display: grid; gap: 5px; padding: 18px 20px; border-right: 1px solid var(--line); }
.identity-strip > div:last-child { border-right: 0; }
.identity-strip span, .identity-strip small { color: var(--muted); font-size: 12px; }
.identity-strip b { color:var(--ink); }
.dormitory-card { display: grid; grid-template-columns: auto minmax(220px, 1fr) repeat(3, minmax(100px, .45fr)); gap: 20px; align-items: center; padding: 20px 24px; border: 1px solid #dce9e4; border-radius: var(--radius-card); background: linear-gradient(100deg, #f1f8f5, #fff); }
.dormitory-icon { display: grid; place-items: center; width: 48px; height: 48px; border-radius: var(--radius-2xl); background: #dcefe7; color: #20705a; font-size: 24px; }
.dormitory-heading, .dormitory-card > div:not(.dormitory-icon) { display: grid; gap: 4px; }
.dormitory-card span, .dormitory-card small { color: var(--muted); font-size: 12px; }
.dormitory-card b { color: #263f38; }
.profile-form { display: grid; gap: 18px; }
.profile-card { padding: 24px; }
.profile-card > header { display: flex; gap: 14px; margin-bottom: 22px; padding-bottom: 16px; border-bottom: 1px solid var(--line); }
.profile-card > header > span { color: var(--teal); font: 800 12px/1 Consolas, monospace; }
.profile-card h3 { margin: 0 0 5px; color:var(--ink); }
.profile-card p { margin: 0; color: var(--muted); font-size: 12px; }
.attention-card { border-top: 3px solid #d89b36; }
.form-grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 0 18px; }
.span-2 { grid-column: span 2; }
:deep(.el-form.is-disabled .el-input__wrapper), :deep(.el-form.is-disabled .el-textarea__inner) { background: var(--surface-muted); color: #364655; }
@media (max-width: 900px) { .identity-strip { grid-template-columns: repeat(2, 1fr); } .form-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); } .dormitory-card { grid-template-columns: auto 1fr 1fr; } }
@media (max-width: 620px) { .profile-hero { align-items: flex-start; flex-direction: column; padding: 22px; } .profile-actions { justify-content: flex-start; } .identity-strip, .form-grid { grid-template-columns: 1fr; } .identity-strip > div { border-right: 0; border-bottom: 1px solid var(--line); } .span-2 { grid-column: auto; } .profile-card { padding: 18px; } .dormitory-card { grid-template-columns: auto 1fr; } .dormitory-card > div:not(.dormitory-icon):not(.dormitory-heading) { grid-column: 2; } }
</style>
