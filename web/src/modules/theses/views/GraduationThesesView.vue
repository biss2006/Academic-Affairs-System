<script setup lang="ts">
import ThesisProposalDialog from '../components/ThesisProposalDialog.vue'
import ThesisWorkflowDialog from '../components/ThesisWorkflowDialog.vue'
import ThesisDefenseBatchDialog from '../components/ThesisDefenseBatchDialog.vue'
import ThesisSelectionDialog from '../components/ThesisSelectionDialog.vue'
import ThesisProcessDialog from '../components/ThesisProcessDialog.vue'
import ThesisAssignmentDialog from '../components/ThesisAssignmentDialog.vue'
import type { ThesisProject } from '../types/graduationTheses'
import { useGraduationThesesPage, type Mode } from '../composables/useGraduationThesesPage'

const {
  t, modes, mode, projectId, workflowId, proposalMode, defenseBatchTab, defenseBatchId, batches,
  batchId, batch, projects, keyword, status, progress, archiveStatus, archiveStatuses, exporting,
  selectionBatchId, selectionDialog, processProjectId, statuses, progressOptions, page, total,
  pageSize, loading, loadingBatches, saving, loadError, colleges, terms, batchDialog, editingBatch,
  batchForm, importDialog, studentNumbers, importRows, importCount, assignmentEditor, navigate,
  openSelection, openProcess, openDefenseBatch, exportArchive, loadProjects, applyFilter,
  initialize, resetFilters, refresh, openBatchForm, mutate, saveBatch, activateBatch, deleteBatch,
  openImport, importStudents, removeStudent,
} = useGraduationThesesPage()
</script>

<template>
  <section class="thesis-page">
    <header class="page-intro">
      <div><h1>{{ t('thesis.title') }}</h1></div>
      <div class="thesis-buttons">
        <el-button @click="openSelection">{{ t('thesisSelection.title') }}</el-button>
        <el-button v-if="mode === 'manage'" type="primary" @click="openBatchForm()">{{ t('thesis.create') }}</el-button>
      </div>
    </header>

    <el-tabs v-if="modes.length > 1" :model-value="mode" @tab-change="name => navigate(name as Mode)">
      <el-tab-pane v-for="tab in modes" :key="tab" :name="tab"
        :label="t(tab === 'review' ? 'thesisDefense.reviewTasks' : tab === 'defense' ? 'thesisDefense.defenseTasks' : `thesis.${tab}`)" />
    </el-tabs>

    <div v-if="mode === 'manage'" v-loading="loadingBatches" class="thesis-batch">
      <template v-if="batch">
        <div class="thesis-toolbar">
          <el-select v-model="batchId" :aria-label="t('thesis.batch')" class="thesis-batch-select" @change="applyFilter">
            <el-option v-for="item in batches" :key="item.id" :value="item.id" :label="`${item.name} · ${item.collegeName}`" />
          </el-select>
          <el-tag :type="batch.isOpen ? 'success' : 'info'">{{ t(batch.isOpen ? 'thesis.opened' : 'thesis.draft') }}</el-tag>
          <div class="thesis-buttons">
            <el-button @click="openBatchForm(batch)">{{ t('thesis.edit') }}</el-button>
            <el-button v-if="!batch.isOpen && !batch.studentCount" :disabled="saving" @click="deleteBatch(batch)">{{ t('thesis.delete') }}</el-button>
            <el-button v-if="!batch.isOpen" type="primary" plain :disabled="saving || !batch.studentCount" @click="activateBatch(batch)">{{ t('thesis.open') }}</el-button>
            <el-button type="primary" @click="openImport">{{ t('thesis.import') }}</el-button>
            <el-button v-if="batch.isOpen" @click="openDefenseBatch('panels')">{{ t('thesisDefense.panels') }}</el-button>
            <el-button v-if="batch.isOpen" @click="openDefenseBatch('results')">{{ t('thesisDefense.results') }}</el-button>
            <el-button v-if="batch.isOpen" :loading="exporting" @click="exportArchive">{{ t('thesisArchive.export') }}</el-button>
          </div>
        </div>
        <div class="thesis-batch-meta">
          <div>{{ batch.termName }} · {{ t('thesis.graduationYear') }} {{ batch.graduationYear }}</div>
          <div>{{ t('thesis.viewDeadline', { date: batch.proposalDeadline }) }}</div>
          <div v-if="batch.manuscriptDeadline">{{ t('thesisDefense.manuscriptDeadline') }} {{ batch.manuscriptDeadline }}</div>
          <dl class="thesis-counts">
            <div><dt>{{ t('thesis.students') }}</dt><dd>{{ batch.studentCount }}</dd></div>
            <div><dt>{{ t('thesis.pending') }}</dt><dd>{{ batch.pendingCount }}</dd></div>
            <div><dt>{{ t('thesis.approved') }}</dt><dd>{{ batch.approvedCount }}</dd></div>
          </dl>
        </div>
      </template>
      <el-empty v-else-if="!loadingBatches && !loadError" :description="t('thesis.noBatch')" />
    </div>

    <el-alert v-if="loadError" :title="loadError" type="error" :closable="false" show-icon>
      <el-button link type="primary" @click="initialize">{{ t('common.reload') }}</el-button>
    </el-alert>

    <div v-if="mode !== 'manage' || batch" class="thesis-roster">
      <form v-if="mode !== 'student'" class="thesis-toolbar" @submit.prevent="applyFilter">
        <el-input v-model="keyword" clearable :placeholder="t('thesis.projectSearch')" :aria-label="t('thesis.projectSearch')" class="thesis-search" @clear="applyFilter" />
        <el-select v-if="proposalMode" v-model="status" clearable :placeholder="t('thesis.status')" :aria-label="t('thesis.status')" class="thesis-filter" @change="applyFilter">
          <el-option v-for="value in statuses" :key="value" :value="value" :label="t(`thesis.statuses.${value}`)" />
        </el-select>
        <el-select v-model="progress" clearable :placeholder="t('thesisDefense.workflow')" :aria-label="t('thesisDefense.workflow')"
          class="thesis-filter" @change="applyFilter">
          <el-option v-for="value in progressOptions" :key="value" :value="value" :label="t(`thesisDefense.progress.${value}`)" />
        </el-select>
        <el-select v-if="mode === 'manage'" v-model="archiveStatus" clearable :placeholder="t('thesisArchive.statusLabel')"
          :aria-label="t('thesisArchive.statusLabel')" class="thesis-filter" @change="applyFilter">
          <el-option v-for="value in archiveStatuses" :key="value" :value="value" :label="t(`thesisArchive.status.${value}`)" />
        </el-select>
        <el-button native-type="submit">{{ t('thesis.search') }}</el-button>
        <el-button @click="resetFilters">{{ t('thesis.resetFilters') }}</el-button>
      </form>
      <el-table v-loading="loading" :data="projects" row-key="id" :empty-text="t('thesis.noProjects')">
        <el-table-column v-if="mode === 'manage'" prop="studentNumber" :label="t('thesis.studentNumber')" min-width="110" />
        <el-table-column v-if="mode !== 'student'" prop="studentName" :label="t('thesis.studentName')" min-width="110" />
        <el-table-column v-if="mode === 'student'" prop="batchName" :label="t('thesis.batch')" min-width="130" />
        <el-table-column :label="t('thesis.thesisTitle')" min-width="180">
          <template #default="{ row }">{{ row.title || t('thesis.unassigned') }}</template>
        </el-table-column>
        <el-table-column v-if="mode !== 'advisor'" :label="t('thesis.supervisor')" min-width="100">
          <template #default="{ row }">{{ row.advisorName || '—' }}</template>
        </el-table-column>
        <el-table-column v-if="proposalMode" :label="t('thesis.status')" min-width="120">
          <template #default="{ row }">
            <el-tag :type="row.proposalStatus === 'Approved' ? 'success' : row.proposalStatus === 'Returned' ? 'warning' : row.proposalStatus === 'Pending' ? 'primary' : 'info'">
              {{ t(`thesis.statuses.${row.proposalStatus}`) }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column :label="t('thesisDefense.workflow')" min-width="150">
          <template #default="{ row }">
            <el-tag v-if="row.proposalStatus === 'Approved' && row.progress" effect="plain">{{ t(`thesisDefense.progress.${row.progress}`) }}</el-tag>
            <span v-else>—</span>
          </template>
        </el-table-column>
        <el-table-column v-if="mode === 'manage' || mode === 'student' || mode === 'advisor'" :label="t('thesisArchive.statusLabel')" min-width="130">
          <template #default="{ row }">
            <el-tag v-if="row.archiveStatus" :type="row.archiveStatus === 'Locked' ? 'success' : row.archiveStatus === 'Returned' ? 'warning' : 'info'">
              {{ t(`thesisArchive.status.${row.archiveStatus}`) }}
            </el-tag>
            <span v-else>—</span>
          </template>
        </el-table-column>
        <el-table-column :label="t('thesis.rowActions')" :min-width="mode === 'manage' ? 300 : 160">
          <template #default="{ row }">
            <div class="thesis-buttons">
              <el-button v-if="proposalMode" link type="primary" @click="navigate(mode, row.id)">
                {{ t(mode === 'advisor' && row.proposalStatus === 'Pending' ? 'thesis.review' : 'thesis.view') }}
              </el-button>
              <el-button v-if="proposalMode && row.title" link type="primary" @click="openProcess(row.id)">{{ t('thesisProcess.title') }}</el-button>
              <el-button v-if="row.proposalStatus === 'Approved' || !proposalMode" link type="primary" @click="navigate(mode, undefined, row.id)">
                {{ row.archiveStatus ? t(`thesisArchive.status.${row.archiveStatus}`) : t('thesisDefense.workflow') }}
              </el-button>
              <template v-if="mode === 'manage'">
                <el-button v-if="row.proposalStatus === 'NotSubmitted' || row.proposalStatus === 'Returned'" link type="primary" @click="assignmentEditor?.openAssignment(row as ThesisProject)">
                  {{ t(row.title ? 'thesis.reassign' : 'thesis.assign') }}
                </el-button>
                <el-button v-if="row.proposalStatus === 'NotSubmitted'" link type="danger" :disabled="saving" @click="removeStudent(row as ThesisProject)">{{ t('thesis.remove') }}</el-button>
              </template>
            </div>
          </template>
        </el-table-column>
      </el-table>
      <el-pagination v-if="total > pageSize" v-model:current-page="page" :total="total" :page-size="pageSize" :disabled="loading" layout="total, prev, pager, next" @current-change="loadProjects" />
    </div>

    <el-dialog v-model="batchDialog" :title="t(editingBatch ? 'thesis.edit' : 'thesis.create')" width="min(540px, 94vw)"
      :close-on-click-modal="false" :show-close="!saving" :close-on-press-escape="!saving">
      <el-form :disabled="saving" label-position="top" @submit.prevent="saveBatch">
        <el-form-item :label="t('thesis.batchName')" required>
          <el-input v-model="batchForm.name" maxlength="120" />
        </el-form-item>
        <template v-if="!editingBatch">
          <el-form-item :label="t('thesis.college')" required>
            <el-select v-model="batchForm.collegeId" filterable>
              <el-option v-for="item in colleges" :key="item.id" :value="item.id" :label="item.name" />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('thesis.term')" required>
            <el-select v-model="batchForm.academicTermId" filterable>
              <el-option v-for="item in terms" :key="item.id" :value="item.id" :label="item.name" />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('thesis.graduationYear')" required>
            <el-input-number v-model="batchForm.graduationYear" :min="2000" :max="2200" :precision="0" />
          </el-form-item>
        </template>
        <el-form-item :label="t('thesis.deadline')" required>
          <el-input v-model="batchForm.proposalDeadline" type="date" />
          <small>{{ t('thesis.deadlineHint') }}</small>
        </el-form-item>
        <el-form-item v-if="!editingBatch" :label="t('thesisSelection.enabled')">
          <el-switch v-model="batchForm.selectionEnabled" />
        </el-form-item>
        <el-form-item v-if="!editingBatch" :label="t('thesisProcess.enabled')"><el-switch v-model="batchForm.processManagementEnabled" /></el-form-item>
        <el-form-item v-if="!editingBatch" :label="t('thesisQuality.enabled')"><el-switch v-model="batchForm.qualityManagementEnabled" /></el-form-item>
        <template v-if="batchForm.qualityManagementEnabled">
          <p>{{ t('thesisQuality.weightsHint') }}</p>
          <el-form-item :label="t('thesisQuality.advisorWeight')" required><el-input-number v-model="batchForm.advisorWeight" :disabled="Boolean(editingBatch)" :min="0" :max="100" :precision="0" /></el-form-item>
          <el-form-item :label="t('thesisQuality.reviewerWeight')" required><el-input-number v-model="batchForm.reviewerWeight" :disabled="Boolean(editingBatch)" :min="0" :max="100" :precision="0" /></el-form-item>
          <el-form-item :label="t('thesisQuality.defenseWeight')" required><el-input-number v-model="batchForm.defenseWeight" :disabled="Boolean(editingBatch)" :min="0" :max="100" :precision="0" /></el-form-item>
        </template>
        <el-form-item v-if="batchForm.selectionEnabled" :label="t('thesisSelection.deadline')" required>
          <el-input v-model="batchForm.selectionDeadline" type="date" />
        </el-form-item>
        <el-form-item :label="t('thesisDefense.manuscriptDeadline')">
          <el-input v-model="batchForm.manuscriptDeadline" type="date" />
          <small>{{ t('thesisDefense.thesisDeadlineHint') }}</small>
        </el-form-item>
        <div class="thesis-dialog-actions">
          <el-button @click="batchDialog = false">{{ t('thesis.cancel') }}</el-button>
          <el-button type="primary" native-type="submit" :loading="saving">{{ t('thesis.save') }}</el-button>
        </div>
      </el-form>
    </el-dialog>

    <el-dialog v-model="importDialog" :title="t('thesis.import')" width="min(580px, 94vw)"
      :close-on-click-modal="false" :show-close="!saving" :close-on-press-escape="!saving">
      <el-form :disabled="saving" label-position="top" @submit.prevent="importStudents">
        <el-form-item :label="t('thesis.studentNumber')" required>
          <el-input v-model="studentNumbers" type="textarea" :rows="5" maxlength="19600" :placeholder="t('thesis.importHint')" />
        </el-form-item>
        <div class="thesis-dialog-actions">
          <el-button @click="importDialog = false">{{ t('thesis.close') }}</el-button>
          <el-button type="primary" native-type="submit" :disabled="!studentNumbers.trim()" :loading="saving">{{ t('thesis.import') }}</el-button>
        </div>
      </el-form>
      <div v-if="importRows.length" class="thesis-import-results" aria-live="polite">
        <p>{{ t('thesis.importSummary', { imported: importCount, total: importRows.length }) }}</p>
        <el-table :data="importRows" max-height="260">
          <el-table-column prop="studentNumber" :label="t('thesis.studentNumber')" min-width="120" />
          <el-table-column :label="t('thesis.status')" min-width="200">
            <template #default="{ row }">{{ t(`thesis.importStatuses.${row.status}`) }}</template>
          </el-table-column>
        </el-table>
      </div>
    </el-dialog>

    <ThesisAssignmentDialog v-if="mode === 'manage'" ref="assignmentEditor" :saving="saving" :refresh="refresh" :mutate="mutate" />

    <ThesisProposalDialog v-if="proposalMode" :project-id="projectId" :mode="proposalMode" @close="navigate(mode)" @changed="refresh" />
    <ThesisWorkflowDialog :project-id="workflowId" @close="navigate(mode)" @changed="refresh" />
    <ThesisProcessDialog :project-id="processProjectId" @close="navigate(mode)" @changed="refresh" />
    <ThesisSelectionDialog v-if="selectionDialog" :key="selectionBatchId" :preferred-batch="selectionBatchId" @close="navigate(mode)" @changed="refresh" />
    <ThesisDefenseBatchDialog :batch-id="defenseBatchId" :tab="defenseBatchTab" @close="defenseBatchId = null" @changed="refresh" />
  </section>
</template>
<style scoped>
.thesis-page { display: grid; gap: 16px; min-width: 0; }
.thesis-toolbar, .thesis-buttons, .thesis-batch-meta, .thesis-counts { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; }
.thesis-batch, .thesis-roster { min-width: 0; padding: 14px; border: 1px solid var(--line); border-radius: var(--radius-card, 12px); background: var(--surface, var(--el-bg-color)); }
.thesis-batch { min-height: 64px; }
.thesis-batch-meta { margin-top: 12px; color: var(--muted); }
.thesis-counts { margin: 0; margin-inline-start: auto; }
.thesis-counts div { display: flex; gap: 5px; align-items: baseline; }
.thesis-counts dd { margin: 0; color: var(--text); font-weight: 650; font-variant-numeric: tabular-nums; }
.thesis-batch-select, .thesis-search { width: min(100%, 320px); }
.thesis-filter { width: min(100%, 160px); }
.thesis-roster .thesis-toolbar { margin-bottom: 10px; }
.thesis-buttons .el-button + .el-button { margin-left: 0; }
.thesis-dialog-actions { display: flex; justify-content: flex-end; gap: 8px; }
.thesis-dialog-actions .el-button + .el-button { margin-left: 0; }
.thesis-import-results { margin-top: 12px; }
.thesis-roster .el-pagination { margin-top: 12px; justify-content: flex-end; }
@media (max-width: 640px) {
  .thesis-counts { width: 100%; margin-inline-start: 0; }
}
</style>
