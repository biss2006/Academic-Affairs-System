<script setup lang="ts">
import { Check, Close, Plus, RefreshRight, Stamp } from '@element-plus/icons-vue'
import { useStudentStatusChangesPage } from '../composables/useStudentStatusChangesPage'

const {
  stepClass, stateTagType, canReview, canReviewReceivingCollege, t, isStudent, canApplyForStudent,
  canCorrect, changes, options, proxyOptions, formOptions, proxyApply, proxyStudentId,
  studentSearch, studentSearchLoading, correctionDialog, correctionStudentId, correctionOptions,
  correctionForm, dischargeDialog, dischargeReports, dischargeDeadlines, dischargeForm, loading,
  applyDialog, reviewDialog, selected, reviewApproved, receivingReview, applyForm, terms, classes,
  courseImpact, impactLoading, impactError, acknowledgeDraftArchive, archiveDialog, archivedGrades,
  experimentEffectsDialog, experimentEffects, experimentFollowUps, canCancelExperiment, reviewForm,
  page, total, actionableTotal, finishedTotal, pageSize, targetClasses, typeLabel, statusLabel,
  stateLabel, passedLabel, resultLabel, steps, dateText, load, openApply, searchStudents,
  selectProxyStudent, openDischargeReport, manageDischargeDeadline, submitDischargeReport,
  openCorrection, selectCorrectionStudent, submitCorrection, submitApply, cancel, openReview,
  submitReview, showArchivedGrades, showExperimentEffects, cancelFollowUpExperiment,
} = useStudentStatusChangesPage()
</script>

<template>
  <div class="page-stack status-change-page">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ t('displayLabels.studentRecordTransfer') }}</span>
        <h2>{{ t(isStudent ? 'statusChanges.studentTitle' : 'statusChanges.reviewTitle') }}</h2><p>{{ t(isStudent ? 'statusChanges.studentDescription' : 'statusChanges.reviewDescription') }}</p>
      </div>
      <el-button
        v-if="isStudent"
        type="primary"
        :icon="Plus"
        :disabled="options?.hasPending || !options?.types?.length"
        @click="openApply(false)"
      >{{ t('statusChanges.apply') }}</el-button><el-button v-else :icon="RefreshRight" @click="() => load()">{{ t('statusChanges.refresh') }}</el-button>
      <el-button v-if="canApplyForStudent" :icon="Plus" @click="openApply(true)">{{ t('statusChangeImpact.proxyApply') }}</el-button>
      <el-button v-if="canCorrect" @click="openCorrection">{{ t('statusChangeImpact.correctionTitle') }}</el-button>
    </section>

    <section v-if="isStudent && options" class="status-identity">
      <div>
        <span>{{ t('displayLabels.currentStudentStatus') }}</span>
        <b>{{ statusLabel(options.status) }}</b><p>{{ t(options.hasPending ? 'statusChanges.pendingHint' : 'statusChanges.availableHint') }}</p>
      </div>
      <div class="status-available">
        <span>{{ t('statusChanges.availableTypes') }}</span><strong v-for="type in options.types" :key="type">{{ typeLabel(type) }}</strong><em v-if="!options.types.length">{{ t('statusChanges.noAvailableTypes') }}</em>
        <template v-if="options.requiresDischargeDate">
          <p v-if="options.dischargeDate">{{ t('statusChangeImpact.retentionUntil', { date: options.retainedUntil }) }}</p>
          <p v-if="options.dischargeDate && options.retentionDaysRemaining <= 90">{{ t('statusChangeImpact.retentionReview') }}</p>
          <el-button @click="openDischargeReport(false)">{{ t('statusChangeImpact.dischargeReport') }}</el-button>
        </template>
      </div>
    </section>

    <section v-if="!isStudent" class="status-review-summary">
      <div><span>{{ t('statusChanges.actionable') }}</span><b>{{ actionableTotal }}</b><small>{{ t('statusChanges.itemUnit') }}</small></div><div><span>{{ t('statusChanges.total') }}</span><b>{{ total }}</b><small>{{ t('statusChanges.itemUnit') }}</small></div><div><span>{{ t('statusChanges.finished') }}</span><b>{{ finishedTotal }}</b><small>{{ t('statusChanges.itemUnit') }}</small></div><p>{{ t('statusChanges.securityNote') }}</p>
    </section>

    <section v-if="canApplyForStudent && dischargeDeadlines.length" class="status-folio-list">
      <article>
        <h3>{{ t('statusChangeImpact.deadlinesTitle') }}</h3>
        <p>{{ t('statusChangeImpact.deadlinesHint') }}</p>
        <el-table :data="dischargeDeadlines" max-height="360">
          <el-table-column :label="t('statusChangeImpact.proxyStudent')"><template #default="scope">{{ scope.row.studentNumber }} · {{ scope.row.studentName }} · {{ scope.row.className }}</template></el-table-column>
          <el-table-column prop="dischargeDate" :label="t('statusChangeImpact.dischargeDate')" />
          <el-table-column prop="retainedUntil" :label="t('statusChangeImpact.referenceDate')" />
          <el-table-column :label="t('statusChangeImpact.deadlineState')"><template #default="scope"><el-tag :type="scope.row.daysRemaining <= 90 ? 'warning' : 'info'">{{ t(scope.row.daysRemaining <= 90 ? 'statusChangeImpact.deadlineReview' : 'statusChangeImpact.deadlineTracked') }}</el-tag></template></el-table-column>
          <el-table-column><template #default="scope"><el-button link @click="manageDischargeDeadline(scope.row)">{{ t('statusChangeImpact.dischargeReport') }}</el-button></template></el-table-column>
        </el-table>
      </article>
    </section>

    <section class="status-folio-list" v-loading="loading">
      <article v-for="change in changes" :key="change.id" :class="{ actionable: canReview(change) }">
        <header>
          <div class="folio-number">
            <span>{{ t('displayLabels.applicationFolio') }}</span>
            <b>{{ change.studentNumber }}</b>
          </div>
          <div class="folio-person">
            <span>{{ change.collegeName }} · {{ change.className }}</span>
            <h3>{{ t('statusChanges.applicationTitle', { name: change.name, type: typeLabel(change.type) }) }}</h3><p>{{ t('statusChanges.transition', { from: statusLabel(change.originalStatus), to: statusLabel(change.targetStatus), date: dateText(change.submittedAt) }) }}</p>
          </div>
          <el-tag :type="stateTagType(change.state)" effect="plain">{{ stateLabel(change.state) }}</el-tag>
        </header>

        <div class="folio-reason">
          <span>{{ t('statusChanges.reason') }}</span>
          <p>{{ change.reason }}</p>
          <p v-if="change.affectedTermName">{{ t(change.type === 'Resumption' ? 'statusChangeImpact.resumptionTerm' : 'statusChangeImpact.affectedTerm') }}: {{ change.affectedTermName }}</p>
          <p v-if="change.targetClassName">{{ t('statusChangeImpact.classTransition') }}: {{ change.originalClassName }} → {{ change.targetClassName }}</p>
          <p v-if="change.serviceStartDate">{{ t('statusChangeImpact.serviceDate') }}: {{ change.serviceStartDate }}</p>
          <p v-if="change.dischargeDate">{{ t('statusChangeImpact.dischargeDate') }}: {{ change.dischargeDate }}</p>
          <p v-if="change.submittedByUserId && change.submittedByUserId !== change.studentUserId">{{ t('statusChangeImpact.proxySubmitted') }} · {{ change.submittedByName || change.submittedByUserId }}</p>
          <p v-if="change.type === 'MajorTransfer' && change.originalCollegeId !== change.targetCollegeId">{{ t(change.receivingCollegeReviewedAt ? 'statusChangeImpact.receivingReviewed' : 'statusChangeImpact.receivingPending') }}<span v-if="change.receivingCollegeReviewComment"> · {{ change.receivingCollegeReviewComment }}</span></p>
        </div>

        <div class="approval-track">
          <div v-for="(step, index) in steps" :key="step.state" :class="stepClass(change, index)">
            <i><el-icon v-if="stepClass(change, index).done"><Check /></el-icon><span v-else>{{ index + 1 }}</span></i>
            <b>{{ step.label }}</b>
            <small>{{ t(stepClass(change, index).done ? 'statusChanges.stepPassed' : stepClass(change, index).active ? 'statusChanges.stepActive' : 'statusChanges.stepWaiting') }}</small>
          </div>
        </div>

        <footer>
          <div v-if="change.reviewComment" class="review-comment">
            <span>{{ t('statusChanges.latestComment') }}</span><b>{{ change.reviewComment }}</b>
          </div>
          <div v-else class="review-comment"><span>{{ t('statusChanges.processId') }}</span><b>{{ change.id.slice(0, 8).toUpperCase() }}</b></div>
          <div class="folio-actions">
            <el-button @click="$router.push({ path: '/approvals', query: { progressType: 'StudentStatusChange', progressId: change.id } })">{{ t('approvalProgress.title') }}</el-button>
            <el-button v-if="change.state === 'Approved' && change.type !== 'DataCorrection'" @click="showArchivedGrades(change)">{{ t('statusChangeImpact.viewArchivedGrades') }}</el-button>
            <el-button v-if="change.state === 'Approved' && change.type !== 'DataCorrection'" @click="showExperimentEffects(change)">{{ t('statusChangeImpact.viewExperimentEffects') }}</el-button>
            <el-button v-if="isStudent && change.state === 'Submitted'" type="danger" plain @click="cancel(change)">{{ t('statusChanges.cancelApplication') }}</el-button>
            <template v-if="canReview(change)">
              <el-button :icon="Close" type="danger" plain @click="openReview(change, false)">{{ t('statusChanges.reject') }}</el-button><el-button :icon="Stamp" type="primary" @click="openReview(change, true)">{{ t('statusChanges.approve') }}</el-button>
            </template>
            <template v-if="canReviewReceivingCollege(change)">
              <el-button type="danger" plain @click="openReview(change, false, true)">{{ t('statusChangeImpact.receivingReject') }}</el-button>
              <el-button type="primary" @click="openReview(change, true, true)">{{ t('statusChangeImpact.receivingApprove') }}</el-button>
            </template>
          </div>
        </footer>
      </article>
      <el-empty v-if="!changes.length && !loading" :description="t(isStudent ? 'statusChanges.emptyStudent' : 'statusChanges.emptyReviewer')" />
      <el-pagination
        v-if="total > pageSize"
        v-model:current-page="page"
        :page-size="pageSize"
        :total="total"
        layout="total, prev, pager, next"
        class="table-pagination"
        @current-change="() => load()"
      />
    </section>

    <el-dialog v-model="applyDialog" :title="t('statusChanges.applyTitle')" width="620px">
      <el-form label-position="top">
        <el-form-item v-if="proxyApply" :label="t('statusChangeImpact.proxyStudent')" required>
          <el-select v-model="proxyStudentId" filterable remote clearable :remote-method="searchStudents" :loading="studentSearchLoading" :placeholder="t('statusChangeImpact.proxyStudentHint')" style="width: 100%" @change="selectProxyStudent">
            <el-option v-for="item in studentSearch" :key="item.id" :value="item.id" :label="`${item.studentNumber} · ${item.name} · ${item.className}`" />
          </el-select>
          <small v-if="proxyOptions?.hasPending">{{ t('statusChanges.pendingHint') }}</small>
          <template v-if="proxyOptions?.requiresDischargeDate">
            <small v-if="proxyOptions.dischargeDate">{{ t('statusChangeImpact.retentionUntil', { date: proxyOptions.retainedUntil }) }}</small>
            <el-button @click="openDischargeReport(true)">{{ t('statusChangeImpact.dischargeReport') }}</el-button>
          </template>
        </el-form-item>
        <el-form-item :label="t('statusChanges.type')">
          <el-radio-group v-model="applyForm.type">
            <el-radio-button v-for="type in formOptions?.types" :key="type" :value="type">{{ typeLabel(type) }}</el-radio-button>
          </el-radio-group>
        </el-form-item>
        <el-form-item :label="t('statusChanges.reason')"><el-input v-model="applyForm.reason" type="textarea" :rows="6" maxlength="1000" show-word-limit :placeholder="t('statusChanges.reasonPlaceholder')" />
        </el-form-item>
        <el-form-item :label="t(applyForm.type === 'Resumption' ? 'statusChangeImpact.resumptionTerm' : 'statusChangeImpact.affectedTerm')">
          <el-select v-model="applyForm.affectedTermId" :placeholder="t('statusChangeImpact.affectedTermRequired')" style="width: 100%">
            <el-option v-for="term in terms" :key="term.id" :label="term.name" :value="term.id" />
          </el-select>
          <small>{{ t(applyForm.type === 'Resumption' ? 'statusChangeImpact.resumptionTermHint' : ['Demotion', 'ClassTransfer', 'MajorTransfer'].includes(applyForm.type) ? 'statusChangeImpact.demotionTermHint' : 'statusChangeImpact.affectedTermHint') }}</small>
        </el-form-item>
        <el-form-item v-if="['Resumption', 'Demotion', 'ClassTransfer', 'MajorTransfer'].includes(applyForm.type)" :label="t('statusChangeImpact.targetClass')">
          <el-select v-model="applyForm.targetClassId" filterable :placeholder="t('statusChangeImpact.targetClassRequired')" style="width: 100%">
            <el-option v-for="item in targetClasses" :key="item.id" :label="`${item.majorName} · ${item.grade} · ${item.name}`" :value="item.id" />
          </el-select>
          <small>{{ t(applyForm.type === 'MajorTransfer' ? 'statusChangeImpact.majorTransferHint' : 'statusChangeImpact.targetClassHint') }}</small>
        </el-form-item>
        <el-form-item v-if="applyForm.type === 'Enlistment'" :label="t('statusChangeImpact.serviceDate')">
          <el-date-picker v-model="applyForm.serviceStartDate" type="date" value-format="YYYY-MM-DD" />
        </el-form-item>
        <el-form-item v-if="applyForm.type === 'Resumption' && formOptions?.requiresDischargeDate" :label="t('statusChangeImpact.dischargeDate')">
          <el-date-picker v-model="applyForm.dischargeDate" type="date" value-format="YYYY-MM-DD" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="applyDialog = false">{{ t('statusChanges.cancel') }}</el-button><el-button type="primary" @click="submitApply">{{ t('statusChanges.submit') }}</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="dischargeDialog" :title="t('statusChangeImpact.dischargeReport')" width="620px">
      <el-alert :title="t('statusChangeImpact.dischargeReportHint')" type="info" :closable="false" show-icon />
      <el-form label-position="top">
        <el-form-item :label="t('statusChangeImpact.dischargeDate')" required><el-date-picker v-model="dischargeForm.dischargeDate" type="date" value-format="YYYY-MM-DD" /></el-form-item>
        <el-form-item :label="t('statusChangeImpact.dischargeNotes')"><el-input v-model="dischargeForm.notes" type="textarea" maxlength="500" show-word-limit /></el-form-item>
      </el-form>
      <el-table :data="dischargeReports" max-height="220">
        <el-table-column prop="dischargeDate" :label="t('statusChangeImpact.dischargeDate')" />
        <el-table-column :label="t('statusChangeImpact.reportedAt')"><template #default="scope">{{ dateText(scope.row.reportedAt) }}</template></el-table-column>
        <el-table-column :label="t('statusChangeImpact.reportedBy')"><template #default="scope">{{ scope.row.reportedByName || scope.row.reportedByUserId }}</template></el-table-column>
        <el-table-column prop="notes" :label="t('statusChangeImpact.dischargeNotes')" />
      </el-table>
      <template #footer><el-button @click="dischargeDialog = false">{{ t('statusChanges.cancel') }}</el-button><el-button type="primary" @click="submitDischargeReport">{{ t('statusChangeImpact.recordDischarge') }}</el-button></template>
    </el-dialog>

    <el-dialog v-model="correctionDialog" :title="t('statusChangeImpact.correctionTitle')" width="620px">
      <el-alert :title="t('statusChangeImpact.correctionHint')" type="warning" :closable="false" show-icon />
      <el-form label-position="top">
        <el-form-item :label="t('statusChangeImpact.proxyStudent')" required>
          <el-select v-model="correctionStudentId" filterable remote clearable :remote-method="searchStudents" :loading="studentSearchLoading" :placeholder="t('statusChangeImpact.proxyStudentHint')" style="width: 100%" @change="selectCorrectionStudent">
            <el-option v-for="item in studentSearch" :key="item.id" :value="item.id" :label="`${item.studentNumber} · ${item.name} · ${item.className}`" />
          </el-select>
        </el-form-item>
        <template v-if="correctionOptions">
          <p>{{ t('statusChangeImpact.correctionCurrent', { status: statusLabel(correctionOptions.status), className: classes.find(x => x.id === correctionOptions.currentClassId)?.name ?? '—' }) }}</p>
          <el-form-item :label="t('statusChangeImpact.correctionStatus')">
            <el-select v-model="correctionForm.targetStatus"><el-option v-for="status in ['Active', 'Suspended', 'Retained', 'Graduated', 'Withdrawn']" :key="status" :value="status" :label="statusLabel(status)" /></el-select>
          </el-form-item>
          <el-form-item :label="t('statusChangeImpact.targetClass')">
            <el-select v-model="correctionForm.targetClassId" filterable style="width: 100%"><el-option v-for="item in classes.filter(x => x.isEnabled)" :key="item.id" :value="item.id" :label="`${item.collegeName} · ${item.majorName} · ${item.name}`" /></el-select>
          </el-form-item>
          <el-form-item :label="t('statusChangeImpact.correctionReason')" required><el-input v-model="correctionForm.reason" type="textarea" :rows="4" maxlength="1000" show-word-limit /></el-form-item>
        </template>
      </el-form>
      <template #footer><el-button @click="correctionDialog = false">{{ t('statusChanges.cancel') }}</el-button><el-button type="primary" @click="submitCorrection">{{ t('statusChangeImpact.correctionConfirm') }}</el-button></template>
    </el-dialog>

    <el-dialog v-model="reviewDialog" :title="t(receivingReview ? (reviewApproved ? 'statusChangeImpact.receivingApprove' : 'statusChangeImpact.receivingReject') : (reviewApproved ? 'statusChanges.approveTitle' : 'statusChanges.rejectTitle'))" width="600px">
      <div v-if="selected" class="review-target">
        <span>{{ selected.studentNumber }}</span>
        <b>{{ t('statusChanges.applicationTitle', { name: selected.name, type: typeLabel(selected.type) }) }}</b>
        <p>{{ selected.collegeName }} · {{ selected.className }}</p>
      </div>
      <el-form label-position="top">
        <div v-if="reviewApproved && ['Suspension', 'Withdrawal', 'Enlistment', 'Demotion', 'ClassTransfer', 'MajorTransfer'].includes(selected?.type)" v-loading="impactLoading">
          <h4>{{ t('statusChangeImpact.courseImpact') }}</h4>
          <p>{{ t('statusChangeImpact.courseImpactHint') }}</p>
          <p>{{ t('statusChangeImpact.experimentBookingHint') }}</p>
          <el-table :data="courseImpact" max-height="260">
            <el-table-column type="expand">
              <template #default="scope">
                <div v-if="scope.row.grade" class="grade-impact-detail">
                  <p>{{ t('statusChangeImpact.gradeSummary', { regular: scope.row.grade.regularScore ?? '—', final: scope.row.grade.finalScore ?? '—', total: scope.row.grade.totalScore ?? '—', exam: t(`studentCurriculum.examStatuses.${scope.row.grade.examStatus}`) }) }}</p>
                  <p>{{ t('statusChangeImpact.gradeResult', { result: resultLabel(scope.row.grade.result), passed: passedLabel(scope.row.grade.isPassed), point: scope.row.grade.gradePoint ?? '—' }) }}</p>
                  <p>{{ t('statusChangeImpact.gradeWeights', { method: t(`statusChangeImpact.evaluation.${scope.row.grade.evaluationMethod}`), regular: scope.row.grade.regularWeight, final: scope.row.grade.finalWeight }) }}</p>
                  <p v-for="item in scope.row.grade.items" :key="item.gradeItemId">{{ item.name }} ({{ item.weight }}%): {{ item.score ?? '—' }}</p>
                  <p v-if="scope.row.grade.notes">{{ scope.row.grade.notes }}</p>
                </div>
              </template>
            </el-table-column>
            <el-table-column prop="termName" :label="t('statusChangeImpact.affectedTerm')" />
            <el-table-column prop="taskName" :label="t('statusChangeImpact.course')" />
            <el-table-column prop="futureExperimentBookings" :label="t('statusChangeImpact.futureExperimentBookings')" width="125" />
            <el-table-column :label="t('statusChangeImpact.disposition')">
              <template #default="scope">{{ t(`statusChangeImpact.impact.${scope.row.disposition}`) }}</template>
            </el-table-column>
          </el-table>
          <el-checkbox v-if="!receivingReview && selected?.state === 'CollegeApproved' && courseImpact.some(x => x.disposition === 'ArchiveDraftGrade')" v-model="acknowledgeDraftArchive">
            {{ t('statusChangeImpact.acknowledgeDraftArchive') }}
          </el-checkbox>
        </div>
        <el-form-item :label="t(reviewApproved ? 'statusChanges.optionalComment' : 'statusChanges.requiredReason')">
          <el-input v-model="reviewForm.comment" type="textarea" :rows="4" maxlength="500" show-word-limit />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="reviewDialog = false">{{ t('statusChanges.cancel') }}</el-button><el-button :disabled="reviewApproved && (impactLoading || impactError || (selected?.state === 'CollegeApproved' && courseImpact.some(x => x.disposition === 'ReviewRequired')) || (!receivingReview && selected?.state === 'CollegeApproved' && courseImpact.some(x => x.disposition === 'ArchiveDraftGrade') && !acknowledgeDraftArchive))" :type="reviewApproved ? 'primary' : 'danger'" @click="submitReview">{{ t(reviewApproved ? 'statusChanges.confirmApprove' : 'statusChanges.confirmReject') }}</el-button>
      </template>
    </el-dialog>
    <el-dialog v-model="archiveDialog" :title="t('statusChangeImpact.viewArchivedGrades')" width="680px">
      <el-empty v-if="!archivedGrades.length" :description="t('statusChangeImpact.noArchivedGrades')" />
      <div v-for="entry in archivedGrades" :key="entry.id" class="grade-impact-detail">
        <h4>{{ entry.taskName }}</h4>
        <p>{{ t('statusChangeImpact.archiveTime', { date: dateText(entry.archivedAt), actor: entry.archivedByUserId }) }}</p>
        <p>{{ t('statusChangeImpact.gradeSummary', { regular: entry.snapshot.regularScore ?? '—', final: entry.snapshot.finalScore ?? '—', total: entry.snapshot.totalScore ?? '—', exam: t(`studentCurriculum.examStatuses.${entry.snapshot.examStatus}`) }) }}</p>
        <p>{{ t('statusChangeImpact.gradeResult', { result: resultLabel(entry.snapshot.result), passed: passedLabel(entry.snapshot.isPassed), point: entry.snapshot.gradePoint ?? '—' }) }}</p>
        <p>{{ t('statusChangeImpact.gradeWeights', { method: t(`statusChangeImpact.evaluation.${entry.snapshot.sheet.evaluationMethod}`), regular: entry.snapshot.sheet.regularWeight, final: entry.snapshot.sheet.finalWeight }) }}</p>
        <p v-for="item in entry.snapshot.items" :key="item.gradeItemId">{{ item.name }} ({{ item.weight }}%): {{ item.score ?? '—' }}</p>
        <p v-if="entry.snapshot.notes">{{ entry.snapshot.notes }}</p>
      </div>
    </el-dialog>
    <el-dialog v-model="experimentEffectsDialog" :title="t('statusChangeImpact.viewExperimentEffects')" width="680px">
      <el-empty v-if="!experimentEffects.length" :description="t('statusChangeImpact.noExperimentEffects')" />
      <el-table v-else :data="experimentEffects">
        <el-table-column prop="taskName" :label="t('statusChangeImpact.course')" />
        <el-table-column prop="projectName" :label="t('statusChangeImpact.experimentProject')" />
        <el-table-column prop="sessionDate" :label="t('statusChangeImpact.experimentDate')" />
        <el-table-column :label="t('statusChangeImpact.experimentCancelledAt')"><template #default="scope">{{ dateText(scope.row.cancelledAt) }}</template></el-table-column>
        <el-table-column prop="reason" :label="t('statusChangeImpact.manualExperimentReason')" />
      </el-table>
      <template v-if="experimentFollowUps.length">
        <h4>{{ t('statusChangeImpact.experimentFollowUp') }}</h4>
        <p>{{ t('statusChangeImpact.experimentFollowUpHint') }}</p>
        <el-table :data="experimentFollowUps">
          <el-table-column prop="projectName" :label="t('statusChangeImpact.experimentProject')" />
          <el-table-column prop="sessionDate" :label="t('statusChangeImpact.experimentDate')" />
          <el-table-column :label="t('statusChangeImpact.experimentPeriods')"><template #default="scope">{{ scope.row.startPeriod }}–{{ scope.row.startPeriod + scope.row.periodCount - 1 }}</template></el-table-column>
          <el-table-column v-if="canCancelExperiment"><template #default="scope"><el-button link type="danger" @click="cancelFollowUpExperiment(scope.row)">{{ t('statusChangeImpact.manualExperimentCancel') }}</el-button></template></el-table-column>
        </el-table>
      </template>
    </el-dialog>
  </div>
</template>
