<script setup lang="ts">
import { useI18n } from "vue-i18n";
import type { GradeReview, RegisterAction, OperationalSheet } from "../types/operations";
import { Check, Promotion } from "@element-plus/icons-vue";

const { t } = useI18n();
const props = defineProps<{
  detail: OperationalSheet;
  review: GradeReview;
  withGradeRegister: RegisterAction;
  statusLabels: Record<string, string>;
}>();
const { openReturnBatch, approveSubmissionBatch, publishSubmissionBatch } = props.review;
</script>

<template>
  <section
    v-if="detail.submissionBatches?.length"
    class="grade-submission-batches"
  >
    <header>
      <div>
        <b>{{
          t("workflowBatch.partialStudentGradePublicationBatches")
        }}</b>
        <small>{{
          t(
            "workflowBatch.eachBatchIsReviewedByTheCollegeAndPublishedByTheUniversitySeparately",
          )
        }}</small>
      </div>
    </header>
    <article
      v-for="batch in detail.submissionBatches"
      :key="batch.id"
    >
      <div class="batch-summary">
        <i :class="batch.status.toLowerCase()">{{
          statusLabels[batch.status]
        }}</i>
        <b>{{
          t("gradesTemplate.countStudents", {
            count: batch.studentCount,
          })
        }}</b>
        <span
          >{{
            batch.students
              .map((student) => student.name)
              .join(t("academicPlanning.separator"))
          }}{{
            batch.studentCount > batch.students.length
              ? t("gradesTemplate.andOthers")
              : ""
          }}</span
        >
        <small v-if="batch.reviewComment">{{
          t("gradesTemplate.returnCommentComment", {
            comment: batch.reviewComment,
          })
        }}</small>
      </div>
      <div class="batch-actions">
        <el-button
          text
          type="primary"
          size="small"
          @click="
            $router.push({
              path: '/approvals',
              query: {
                progressType: 'GradeSubmissionBatch',
                progressId: batch.id,
              },
            })
          "
          >{{ t("approvalProgress.title") }}</el-button
        >
        <el-button
          v-if="
            detail.canReviewBatches && batch.status === 'Submitted'
          "
          type="danger"
          plain
          size="small"
          @click="openReturnBatch(batch)"
          >{{ t("adjustmentBatch.return") }}</el-button
        >
        <el-button
          v-if="
            detail.canReviewBatches && batch.status === 'Submitted'
          "
          type="success"
          size="small"
          :icon="Check"
          @click="withGradeRegister(() => approveSubmissionBatch(batch))"
          >{{ t("workflowBatch.approve") }}</el-button
        >
        <el-button
          v-if="
            detail.canPublishBatches && batch.status === 'Approved'
          "
          type="primary"
          size="small"
          :icon="Promotion"
          @click="withGradeRegister(() => publishSubmissionBatch(batch))"
          >{{ t("batchBusiness.finalPublication") }}</el-button
        >
      </div>
    </article>
  </section>
</template>

<style scoped>
.grade-submission-batches {
  margin: 12px 16px 0;
  border: 1px solid #d8e2ef;
  border-radius: var(--radius-control);
  background: #f8fbff;
}
.grade-submission-batches > header {
  padding: 10px 12px;
  border-bottom: 1px solid #d8e2ef;
}
.grade-submission-batches > header div {
  display: flex;
  align-items: baseline;
  gap: 10px;
}
.grade-submission-batches > header small {
  color: var(--muted);
}
.grade-submission-batches article {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 10px 12px;
}
.grade-submission-batches article + article {
  border-top: 1px solid #e5ebf3;
}
.batch-summary {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}
.batch-summary i {
  padding: 2px 7px;
  border-radius: 999px;
  background: #e7edf6;
  font-style: normal;
  font-size: 11px;
}
.batch-summary i.submitted {
  color: #8a5a00;
  background: #fff1ce;
}
.batch-summary i.approved {
  color: #176b52;
  background: #dff4eb;
}
.batch-summary i.published {
  color: #315a9b;
  background: #e4edfb;
}
.batch-summary i.returned {
  color: #a33b35;
  background: #fde7e5;
}
.batch-summary span,
.batch-summary small {
  color: var(--muted);
  font-size: 12px;
}
.batch-summary small {
  width: 100%;
}
.batch-actions {
  display: flex;
  gap: 6px;
  flex-shrink: 0;
}
</style>
