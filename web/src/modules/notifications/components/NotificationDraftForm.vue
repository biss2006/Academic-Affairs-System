<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { defineAsyncComponent } from "vue";
import { EditPen, Promotion } from "@element-plus/icons-vue";

const { t } = useI18n();
const title = defineModel<string>("title", { required: true });
const content = defineModel<string>("content", { required: true });
defineProps<{
  editorTextLength: number;
  recipientCount: number;
  audienceName: string;
  sending: boolean;
  recipientLoading: boolean;
}>();
const emit = defineEmits<{ send: [] }>();
const NotificationRichTextEditor = defineAsyncComponent(
  () => import("./NotificationRichTextEditor.vue"),
);
</script>

<template>
  <el-form class="compose-form" label-position="top">
    <div class="workspace-heading">
      <div>
        <el-icon><EditPen /></el-icon>
        <span>02</span>
      </div>
      <h3>{{ t("notificationBatch.editMessage") }}</h3>
    </div>

    <div class="compose-heading">
      <div>
        <span>{{ t("notificationBatch.generalNotice2") }}</span>
        <small>{{
          t(
            "notificationBatch.gradeCourseSelectionAndOtherWorkflowNotificationsAreStillSentAutomatically",
          )
        }}</small>
      </div>
    </div>

    <el-form-item :label="t('notificationBatch.messageTitle')" required>
      <el-input
        v-model="title"
        maxlength="200"
        show-word-limit
        :placeholder="
          t('notificationBatch.summarizeTheMatterInOneSentence')
        "
      />
    </el-form-item>

    <el-form-item
      :label="t('notificationBatch.messageContent')"
      required
      class="editor-form-item"
    >
      <NotificationRichTextEditor v-model="content" />
      <div class="editor-footnote">
        <span>{{
          t(
            "notificationBatch.tablesLinksAndExternalImagesAreSupportedUseHTTPSImageURLsLocalFilesAreNotUploaded",
          )
        }}</span>
        <b :class="{ warning: content.length > 18000 }">
          {{
            t("notificationBatch.charsCharactersSourceLength20000", {
              chars: editorTextLength,
              length: content.length,
            })
          }}
        </b>
      </div>
    </el-form-item>

    <div class="compose-actions">
      <span>
        {{
          t("notificationBatch.willBeSentToCountAccounts", {
            count: recipientCount,
          })
        }}
        <small>{{ audienceName }}</small>
      </span>
      <el-button
        type="primary"
        :icon="Promotion"
        :loading="sending"
        :disabled="recipientLoading"
        @click="emit('send')"
      >
        {{ t("notificationBatch.confirmSend") }}
      </el-button>
    </div>
  </el-form>
</template>

<style scoped src="../composerHeading.css"></style>
<style scoped>
.compose-heading {
  display: flex;
  align-items: center;
  margin: -4px 0 18px;
  padding: 10px 12px;
  color:var(--ink);
  background: var(--surface-muted);
  border-left: 3px solid var(--teal);
}

.compose-heading > div {
  display: flex;
  align-items: baseline;
  gap: 10px;
}

.compose-heading span {
  color: var(--ink);
  font-size: 11px;
  font-weight: 650;
}

.compose-heading small {
  color: var(--muted);
  font-size: 9px;
}

.editor-form-item :deep(.el-form-item__content) {
  display: block;
}

.editor-form-item :deep(.ck-editor) {
  width: 100%;
}

.editor-form-item :deep(.ck.ck-toolbar) {
  border-color: var(--message-line);
  border-radius: 0;
  background: #f7f8fa;
}

.editor-form-item :deep(.ck.ck-editor__main > .ck-editor__editable) {
  min-height: 250px;
  max-height: 430px;
  color: var(--ink);
  border-color: var(--message-line);
  border-radius: 0;
  box-shadow: none;
  font-family: inherit;
  font-size: 13px;
}

.editor-form-item :deep(.ck.ck-editor__main > .ck-editor__editable.ck-focused) {
  border-color: var(--indigo);
  box-shadow: inset 0 0 0 1px var(--indigo);
}

.editor-footnote {
  width: 100%;
  margin-top: 7px;
  display: flex;
  justify-content: space-between;
  gap: 12px;
  color: var(--muted);
  font-size: 9px;
}

.editor-footnote b {
  color: #6a7384;
  font-weight: 500;
}

.editor-footnote b.warning {
  color: #b45309;
}

.compose-actions {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding-top: 17px;
  border-top: 1px solid #e9edf3;
}

.compose-actions span {
  color:var(--muted);
  font-size: 11px;
}

.compose-actions span b {
  color: var(--indigo);
  font:
    700 16px/1 Consolas,
    monospace;
}

.compose-actions span small {
  display: block;
  margin-top: 3px;
  color: var(--muted);
  font-size: 9px;
}

@media (max-width: 760px) {
  .compose-actions {
    align-items: stretch;
  }
  .compose-form {
    padding: 22px 18px 24px;
  }

  .compose-actions {
    flex-direction: column;
    gap: 12px;
  }

  .compose-actions .el-button {
    width: 100%;
  }

  .editor-footnote {
    align-items: flex-start;
    flex-direction: column;
  }
}
</style>
