<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { getDisplayLocale } from "../../../i18n";
import { approvalDefinition, approvalRoute, useApprovalLabels } from "../approvalRegistry";
import { approvalPageSize, type ReviewedApproval } from "../api/approvalQueries";

const { t } = useI18n();
const { approvalCountLabel } = useApprovalLabels();
const reviewedPage = defineModel<number>("page", { required: true });
defineProps<{ reviewed: ReviewedApproval[]; reviewedTotal: number }>();
defineEmits<{ progress: [type: string, id: string]; reload: [] }>();
</script>

<template>
  <div class="appr-list">
    <article v-for="(item, index) in reviewed" :key="`${item.type}-${item.id}-${item.time}-${index}`" class="appr-card">
      <el-tag size="small">{{ approvalCountLabel(item.type) }}</el-tag>
      <el-tag v-if="item.approved != null" size="small" :type="item.approved ? 'success' : 'danger'">{{ item.approved ? t('approvalCenter.reviewed.approved') : t('approvalCenter.reviewed.returned') }}</el-tag>
      <div class="appr-body">
        <b>{{ item.title }}</b>
        <p v-if="item.comment">{{ item.comment }}</p>
        <small>{{ new Date(item.time).toLocaleString(getDisplayLocale()) }}</small>
      </div>
      <div class="appr-actions">
        <el-button v-if="approvalDefinition(item.type)?.progress" size="small" text type="primary" @click="$emit('progress', item.type, item.id)">{{ t('approvalProgress.title') }}</el-button>
        <el-button v-if="approvalRoute(item.type)" size="small" text type="primary" @click="$router.push({ path: approvalRoute(item.type), query: item.type === 'StudentDiscipline' ? { id: item.id } : {} })">{{ t('approvalBatch.view') }}</el-button>
      </div>
    </article>
    <el-empty v-if="!reviewed.length" :description="t('approvalCenter.reviewed.empty')" />
    <el-pagination v-if="reviewedTotal > approvalPageSize" v-model:current-page="reviewedPage" class="approval-pagination" layout="prev, pager, next" :page-size="approvalPageSize" :total="reviewedTotal" @current-change="$emit('reload')" />
    <small>{{ t('approvalCenter.reviewed.hint') }}</small>
  </div>
</template>
<style scoped src="../approvalCards.css"></style>
