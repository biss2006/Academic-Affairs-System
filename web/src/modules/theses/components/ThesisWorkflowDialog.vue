<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import AttachmentFileList from '../../../components/AttachmentFileList.vue'
import AttachmentPicker from '../../../components/AttachmentPicker.vue'
import ThesisArchiveSection from './ThesisArchiveSection.vue'
import ThesisTeacherPicker from './ThesisTeacherPicker.vue'
import http, { apiErrorMessage } from '../../../api/http'
import { downloadApiFile } from '../../../api/excel'
import type { DefenseDecision, DefensePanel, ProposalFile, ThesisManuscript, ThesisWorkflow } from '../types/graduationTheses'

const props = defineProps<{ projectId: string | null }>()
const emit = defineEmits<{ close: []; changed: [] }>()
const { t, locale } = useI18n()
const workflow = ref<ThesisWorkflow>()
const panels = ref<DefensePanel[]>([])
const note = ref('')
const files = ref<File[]>([])
const reviewer = ref('')
const panelId = ref('')
const upload = ref(false)
const score = ref<number>()
const reviewScore = ref<number>()
const decision = ref<DefenseDecision>()
const decisions: DefenseDecision[] = ['Passed', 'Revise', 'Redefend', 'Failed']
const loading = ref(false)
const saving = ref(false)
const archiveSaving = ref(false)
const errorText = ref('')
const latest = computed(() => workflow.value?.manuscripts[0])
const lastRound = computed(() => workflow.value?.rounds[0])
let requestId = 0

watch(() => props.projectId, id => {
  requestId++
  workflow.value = undefined
  panels.value = []
  reset()
  errorText.value = ''
  loading.value = false
  if (id) void load(id)
}, { immediate: true })

function reset() {
  note.value = ''
  files.value = []
  reviewer.value = ''
  panelId.value = ''
  upload.value = false
  score.value = undefined
  reviewScore.value = undefined
  decision.value = undefined
}

function dateText(date: string) {
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Shanghai',
  }).format(new Date(date))
}

function path(id: string) {
  return `/graduation-theses/projects/${id}`
}

async function load(id: string) {
  const request = ++requestId
  loading.value = true
  errorText.value = ''
  try {
    const { data } = await http.get<ThesisWorkflow>(`${path(id)}/workflow`)
    if (request !== requestId) return
    workflow.value = data
    reviewer.value = data.manuscripts[0]?.reviewerId ?? ''
    if (data.canSchedule) {
      const response = await http.get<DefensePanel[]>(`/graduation-theses/batches/${data.batchId}/defense-panels`)
      if (request !== requestId) return
      panels.value = response.data
      panelId.value = data.progress === 'DefenseScheduled' ? data.rounds[0]?.panelId ?? '' : ''
    }
  } catch (error) {
    if (request === requestId) errorText.value = apiErrorMessage(error)
  } finally {
    if (request === requestId) loading.value = false
  }
}

async function run(action: (current: ThesisWorkflow) => Promise<unknown>, message = 'thesis.saved') {
  const current = workflow.value
  if (!current || saving.value) return
  saving.value = true
  try {
    await action(current)
    ElMessage.success(t(message))
    if (props.projectId === current.id) {
      reset()
      await load(current.id)
    }
    emit('changed')
  } catch (error) {
    if (error !== 'cancel' && error !== 'close') ElMessage.error(apiErrorMessage(error))
  } finally {
    saving.value = false
  }
}

async function submit() {
  if (files.value.length !== 1) return
  await run(current => {
    const form = new FormData()
    form.append('Revision', current.revision)
    form.append('Note', note.value.trim())
    form.append('Files', files.value[0]!)
    return http.post(`${path(current.id)}/manuscripts`, form)
  })
}

async function review(approved: boolean, role: 'advisor-review' | 'review') {
  if (!latest.value) return
  const comment = note.value.trim()
  if ((!approved || role === 'review') && !comment) {
    ElMessage.warning(t('thesisDefense.noteRequired'))
    return
  }
  const id = latest.value.id
  if (approved && workflow.value?.requiresReviewScore && reviewScore.value == null) return ElMessage.warning(t('thesisQuality.scoreRequired'))
  await run(current => http.post(`${path(current.id)}/manuscripts/${id}/${role}`,
    { approved, note: comment, revision: current.revision, score: current.requiresReviewScore ? reviewScore.value : undefined }))
}

async function reviewEligibility(approved: boolean) {
  if (!note.value.trim()) return ElMessage.warning(t('thesisDefense.noteRequired'))
  await run(current => http.post(`${path(current.id)}/defense-eligibility`, { approved, note: note.value.trim(), revision: current.revision }))
}

async function assign() {
  if (!latest.value || !reviewer.value) return
  const manuscript = latest.value.id
  await run(current => http.put(`${path(current.id)}/manuscripts/${manuscript}/reviewer`,
    { reviewerId: reviewer.value, revision: current.revision }))
}

async function schedule() {
  if (!panelId.value) return
  await run(current => http.post(`${path(current.id)}/defense-rounds`, { panelId: panelId.value, revision: current.revision }))
}

async function record() {
  if (!lastRound.value || !decision.value || score.value == null) return
  if (decision.value !== 'Passed' && !note.value.trim()) return ElMessage.warning(t('thesisDefense.noteRequired'))
  const id = lastRound.value.id
  await run(current => http.post(`${path(current.id)}/defense-rounds/${id}/decision`, {
    decision: decision.value, score: score.value, note: note.value.trim(), revision: current.revision,
  }))
}

async function publish() {
  await run(async current => {
    await ElMessageBox.confirm(t('thesisDefense.publishConfirm', { count: 1 }), t('thesisDefense.publishOne'), { type: 'warning' })
    await http.post(`/graduation-theses/batches/${current.batchId}/publish-results`, {
      results: [{ id: current.id, revision: current.revision }],
    })
  }, 'thesisDefense.publishSuccess')
}

async function download(manuscript: ThesisManuscript, file: ProposalFile) {
  if (!workflow.value) return
  try {
    await downloadApiFile(`${path(workflow.value.id)}/manuscripts/${manuscript.id}/attachments/${file.id}`,
      file.fileName, undefined, file.fileName)
  } catch (error) {
    ElMessage.error(apiErrorMessage(error))
  }
}

function versionNumber(id: string) {
  return workflow.value?.manuscripts.find(version => version.id === id)?.version
}
</script>

<template>
  <el-dialog :model-value="Boolean(projectId)" :title="t('thesisDefense.workflow')" width="min(720px, 94vw)"
    :close-on-click-modal="false" :show-close="!saving && !archiveSaving" :close-on-press-escape="!saving && !archiveSaving" @close="emit('close')">
    <div v-loading="loading" class="thesis-workflow">
      <el-alert v-if="errorText" :title="errorText" type="error" :closable="false" show-icon>
        <el-button v-if="projectId" link type="primary" @click="load(projectId)">{{ t('common.reload') }}</el-button>
      </el-alert>
      <template v-if="workflow">
        <el-alert v-if="workflow.midtermReady === false" :title="t('thesisProcess.gateHint')" type="info" :closable="false" />
        <header class="workflow-heading">
          <div>
            <h3>{{ workflow.title || t('thesis.unassigned') }}</h3>
            <p>{{ workflow.studentName }}<template v-if="workflow.manuscriptDeadline">
              · {{ t('thesisDefense.manuscriptDeadline') }} {{ workflow.manuscriptDeadline }}
            </template></p>
          </div>
          <el-tag v-if="workflow.proposalStatus === 'Approved'">{{ t(`thesisDefense.progress.${workflow.progress}`) }}</el-tag>
        </header>
        <el-alert v-if="workflow.proposalStatus !== 'Approved'" :title="t('thesisDefense.eligibleHint')" type="info" :closable="false" />

        <section v-if="workflow.result" class="workflow-result">
          <h4>{{ t('thesisDefense.result') }}</h4>
          <strong v-if="workflow.result.decision">{{ t(`thesisDefense.decisions.${workflow.result.decision}`) }}</strong>
          <span v-if="workflow.result.score != null"> · {{ t(workflow.qualityManagementEnabled ? 'thesisQuality.overallScore' : 'thesisDefense.score') }} {{ workflow.result.score }}</span>
          <p v-if="workflow.result.advisorScore != null && workflow.result.reviewerScore != null && workflow.result.defenseScore != null">{{ t('thesisQuality.scoreBreakdown', { advisor: workflow.result.advisorScore, reviewer: workflow.result.reviewerScore, defense: workflow.result.defenseScore }) }}</p>
          <p v-if="workflow.result.note">{{ workflow.result.note }}</p>
          <small v-if="workflow.resultPublishedAt">{{ t('thesisDefense.decidedAt', { date: dateText(workflow.resultPublishedAt) }) }}</small>
        </section>

        <el-form v-if="workflow.canSubmit && upload" label-position="top" @submit.prevent="submit">
          <el-form-item :label="t('thesis.note')">
            <el-input v-model="note" type="textarea" maxlength="1000" :rows="3" />
          </el-form-item>
          <AttachmentPicker policy-endpoint="/graduation-theses/manuscript-policy" @change="files = $event" />
          <el-button native-type="submit" type="primary" :loading="saving" :disabled="files.length !== 1">
            {{ t('thesisDefense.submit') }}
          </el-button>
        </el-form>
        <div v-else-if="workflow.canSubmit">
          <el-button type="primary" @click="upload = true">
            {{ t(workflow.progress === 'RevisionRequired' ? 'thesisDefense.submitRevision' : 'thesisDefense.submit') }}
          </el-button>
        </div>

        <el-form v-if="workflow.canAdvise || workflow.canReview" label-position="top" @submit.prevent>
          <el-form-item v-if="workflow.requiresReviewScore" :label="t('thesisQuality.reviewScore')" required><el-input-number v-model="reviewScore" :min="0" :max="100" :precision="2" /></el-form-item>
          <el-form-item :label="t(workflow.canReview ? 'thesisDefense.reviewNote' : 'thesis.reviewNote')">
            <el-input v-model="note" type="textarea" :rows="3" maxlength="1000" />
          </el-form-item>
          <el-button :disabled="saving" @click="review(false, workflow.canReview ? 'review' : 'advisor-review')">
            {{ t(workflow.canReview ? 'thesisDefense.declineDefense' : 'thesisDefense.return') }}
          </el-button>
          <el-button type="primary" :loading="saving" @click="review(true, workflow.canReview ? 'review' : 'advisor-review')">
            {{ t(workflow.canReview ? 'thesisDefense.allowDefense' : 'thesisDefense.approve') }}
          </el-button>
        </el-form>

        <el-form v-if="workflow.canAssignReviewer && latest" label-position="top" @submit.prevent="assign">
          <el-form-item :label="t('thesisDefense.reviewer')" required>
            <ThesisTeacherPicker :batch-id="workflow.batchId" :model-value="reviewer"
              :selected="latest.reviewerId && latest.reviewerName ? [{ id: latest.reviewerId, name: latest.reviewerName }] : []"
              @update:model-value="reviewer = String($event)" />
          </el-form-item>
          <el-button type="primary" native-type="submit" :loading="saving" :disabled="!reviewer">
            {{ t('thesisDefense.assignReviewer') }}
          </el-button>
        </el-form>

        <el-form v-if="workflow.canReviewEligibility" label-position="top" @submit.prevent>
          <el-alert :title="t('thesisQuality.eligibilityHint')" :closable="false" type="info" />
          <p v-if="workflow.eligibilityNote">{{ workflow.eligibilityNote }}</p>
          <el-form-item :label="t('thesisQuality.eligibilityNote')" required><el-input v-model="note" type="textarea" maxlength="1000" :rows="3" /></el-form-item>
          <el-button :disabled="saving" @click="reviewEligibility(false)">{{ t('thesisQuality.holdEligibility') }}</el-button>
          <el-button type="primary" :loading="saving" @click="reviewEligibility(true)">{{ t('thesisQuality.approveEligibility') }}</el-button>
        </el-form>
        <el-form v-if="workflow.canSchedule && (!workflow.qualityManagementEnabled || workflow.eligibilityApproved)" label-position="top" @submit.prevent="schedule">
          <el-form-item :label="t('thesisDefense.panel')" required>
            <el-select v-model="panelId" filterable :disabled="!panels.length">
              <el-option v-for="panel in panels" :key="panel.id" :value="panel.id" :label="`${panel.name} · ${dateText(panel.startsAt)}`" />
            </el-select>
          </el-form-item>
          <p v-if="!panels.length">{{ t('thesisDefense.noPanels') }}</p>
          <el-button type="primary" native-type="submit" :disabled="!panelId" :loading="saving">{{ t('thesisDefense.assignSchedule') }}</el-button>
        </el-form>

        <el-form v-if="workflow.canRecordDefense" class="workflow-score" label-position="top" @submit.prevent="record">
          <el-alert v-if="workflow.qualityManagementEnabled" :title="t('thesisQuality.formula', { advisor: workflow.advisorWeight, reviewer: workflow.reviewerWeight, defense: workflow.defenseWeight })" :closable="false" type="info" />
          <el-form-item :label="t('thesisDefense.decision')" required>
            <el-select v-model="decision" :placeholder="t('thesisDefense.chooseDecision')">
              <el-option v-for="value in decisions" :key="value" :value="value" :label="t(`thesisDefense.decisions.${value}`)" />
            </el-select>
          </el-form-item>
          <el-form-item :label="t(workflow.qualityManagementEnabled ? 'thesisQuality.defenseScore' : 'thesisDefense.score')" required>
            <el-input-number v-model="score" :min="0" :max="100" :precision="2" />
          </el-form-item>
          <el-form-item :label="t('thesisDefense.decisionNote')">
            <el-input v-model="note" type="textarea" maxlength="1000" :rows="3" />
          </el-form-item>
          <el-button type="primary" native-type="submit" :loading="saving" :disabled="!decision || score == null">
            {{ t('thesisDefense.record') }}
          </el-button>
        </el-form>
        <div v-if="workflow.canPublish">
          <el-button type="primary" :loading="saving" @click="publish">{{ t('thesisDefense.publishOne') }}</el-button>
        </div>

        <ThesisArchiveSection v-if="workflow.canViewArchive && workflow.resultPublishedAt && workflow.result?.decision === 'Passed'"
          :key="workflow.id" :project-id="workflow.id" @busy="archiveSaving = $event" @changed="emit('changed')" />

        <section v-if="workflow.proposalStatus === 'Approved'">
          <h4>{{ t('thesisDefense.manuscriptHistory') }}</h4>
          <p v-if="!workflow.manuscripts.length">{{ t('thesisDefense.noVersions') }}</p>
          <article v-for="item in workflow.manuscripts" :key="item.id" class="workflow-record">
            <strong>{{ t('thesis.version', { number: item.version }) }}<template v-if="item.isDefenseRevision"> · {{ t('thesisDefense.defenseRevision') }}</template></strong>
            <time :datetime="item.createdAt">{{ dateText(item.createdAt) }}</time>
            <p v-if="item.studentNote">{{ item.studentNote }}</p>
            <AttachmentFileList :files="item.files" @download="file => download(item, file)" />
            <p v-if="item.advisorApproved != null">
              {{ t('thesisDefense.advisorReview') }} · {{ t(item.advisorApproved ? 'thesisDefense.approved' : 'thesisDefense.returned') }}
              <template v-if="item.advisorNote"> · {{ item.advisorNote }}</template>
            </p>
            <p v-if="item.reviewerName">{{ t('thesisDefense.reviewer') }} · {{ item.reviewerName }}</p>
            <p v-if="item.admittedToDefense != null">
              {{ t(item.admittedToDefense ? 'thesisDefense.allowDefense' : 'thesisDefense.declineDefense') }} · {{ item.reviewerNote }}
            </p>
          </article>
        </section>
        <section v-if="workflow.rounds.length">
          <h4>{{ t('thesisDefense.defenseHistory') }}</h4>
          <article v-for="round in workflow.rounds" :key="round.id" class="workflow-record">
            <strong>{{ t('thesisDefense.round', { number: round.round }) }} · {{ round.panelName }}</strong>
            <p>{{ dateText(round.startsAt) }} · {{ round.location }}
              <template v-if="versionNumber(round.manuscriptId)"> · {{ t('thesisDefense.paperForRound', { number: versionNumber(round.manuscriptId) }) }}</template>
            </p>
            <p v-if="round.decision">{{ t(`thesisDefense.decisions.${round.decision}`) }}
              <template v-if="round.score != null"> · {{ t('thesisDefense.score') }} {{ round.score }}</template>
            </p>
            <p v-if="round.note">{{ round.note }}</p>
          </article>
        </section>
      </template>
    </div>
  </el-dialog>
</template>

<style scoped>
.thesis-workflow { min-height: 72px; display: grid; gap: 16px; }
.workflow-heading { display: flex; flex-wrap: wrap; align-items: flex-start; justify-content: space-between; gap: 8px 16px; }
.workflow-heading h3, .thesis-workflow h4 { margin: 0 0 6px; color: var(--text); }
.workflow-heading p, .thesis-workflow section p { margin: 4px 0; white-space: pre-wrap; overflow-wrap: anywhere; }
.workflow-result, .workflow-record { border-top: 1px solid var(--line); padding: 10px 0; }
.workflow-record time { display: block; color: var(--muted); font-size: 12px; }
</style>
