<script setup lang="ts">
import { computed } from 'vue'
import DOMPurify from 'dompurify'

const props = defineProps<{
  content: string
  rich?: boolean
}>()

const safeHtml = computed(() => DOMPurify.sanitize(props.content, {
  ALLOWED_TAGS: [
    'p', 'br', 'strong', 'b', 'em', 'i', 'u', 's',
    'h2', 'h3', 'h4', 'ul', 'ol', 'li', 'blockquote', 'a',
  ],
  ALLOWED_ATTR: ['href', 'target', 'rel'],
  ALLOW_DATA_ATTR: false,
}))
</script>

<template>
  <div v-if="rich" class="rich-message-content" v-html="safeHtml" />
  <p v-else class="plain-message-content">{{ content }}</p>
</template>

<style scoped>
.plain-message-content {
  margin: 0;
  white-space: pre-wrap;
}

.rich-message-content {
  overflow-wrap: anywhere;
  color: inherit;
  font-size: inherit;
  line-height: 1.75;
}

.rich-message-content :deep(p),
.rich-message-content :deep(ul),
.rich-message-content :deep(ol),
.rich-message-content :deep(blockquote) {
  margin: 0 0 .65em;
}

.rich-message-content :deep(p:last-child),
.rich-message-content :deep(ul:last-child),
.rich-message-content :deep(ol:last-child),
.rich-message-content :deep(blockquote:last-child) {
  margin-bottom: 0;
}

.rich-message-content :deep(h2),
.rich-message-content :deep(h3),
.rich-message-content :deep(h4) {
  margin: .8em 0 .35em;
  color: var(--ink);
  font-family: inherit;
}

.rich-message-content :deep(h2) { font-size: 1.25em; }
.rich-message-content :deep(h3) { font-size: 1.12em; }
.rich-message-content :deep(h4) { font-size: 1em; }

.rich-message-content :deep(ul),
.rich-message-content :deep(ol) {
  padding-left: 1.5em;
}

.rich-message-content :deep(blockquote) {
  padding: .55em .9em;
  border-left: 3px solid var(--teal);
  background: #f3f8f7;
}

.rich-message-content :deep(a) {
  color: var(--indigo);
  text-decoration: underline;
  text-underline-offset: 2px;
}
</style>
