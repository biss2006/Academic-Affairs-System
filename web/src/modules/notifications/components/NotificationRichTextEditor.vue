<script setup lang="ts">
import { Ckeditor } from '@ckeditor/ckeditor5-vue'
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  ClassicEditor,
  type EditorConfig,
} from 'ckeditor5'
import { textPlugins, mediaPlugins } from '../../../components/richTextPlugins'
import 'ckeditor5/ckeditor5.css'

const model = defineModel<string>({ required: true })
const { locale, t } = useI18n()

const editorConfig = computed<EditorConfig>(() => ({
  licenseKey: import.meta.env.VITE_CKEDITOR_LICENSE_KEY || 'GPL',
  plugins: [
    ...textPlugins,
    ...mediaPlugins,
  ],
  toolbar: {
    items: [
      'heading', '|', 'bold', 'italic', 'link', '|', 'insertTable', 'insertImage',
      '|', 'bulletedList', 'numberedList', 'blockQuote', '|', 'undo', 'redo',
    ],
    shouldNotGroupWhenFull: false,
  },
  heading: {
    options: [
      { model: 'paragraph', title: t('shared.editor.body'), class: 'ck-heading_paragraph' },
      { model: 'heading2', view: 'h2', title: t('shared.editor.heading'), class: 'ck-heading_heading2' },
      { model: 'heading3', view: 'h3', title: t('shared.editor.subheading'), class: 'ck-heading_heading3' },
    ],
  },
  link: { addTargetToExternalLinks: true, defaultProtocol: 'https://' },
  image: {
    insert: { integrations: ['insertImageViaUrl'] },
    toolbar: [
      'toggleImageCaption', 'imageTextAlternative', '|', 'imageStyle:inline',
      'imageStyle:wrapText', 'imageStyle:breakText', '|', 'resizeImage', 'linkImage',
    ],
  },
  table: {
    contentToolbar: [
      'tableColumn', 'tableRow', 'mergeTableCells', 'toggleTableCaption',
      'tableProperties', 'tableCellProperties',
    ],
  },
}))
</script>

<template>
  <Ckeditor
    :key="locale"
    v-model="model"
    :editor="ClassicEditor"
    :config="editorConfig"
  />
</template>
