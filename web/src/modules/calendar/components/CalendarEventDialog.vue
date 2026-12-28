<script setup lang="ts">
import { ref } from "vue";
import { useI18n } from "vue-i18n";
import { ElMessage } from "element-plus";
import http, { apiErrorMessage } from "../../../api/http";
import { academicTermLabel, defaultAcademicTermId, type AcademicTermLike } from "../../../utils/academicTerms";
import type { CalendarEvent } from "../types/event";

const props = defineProps<{
  terms: AcademicTermLike[];
  termId: string;
  today: string;
  roles: string[][];
  kinds: (number | string)[][];
}>();
const { t } = useI18n();
const emit = defineEmits<{ saved: [] }>();
const dialogVisible = ref(false);
const saving = ref(false);
const editingId = ref<string>();
type Draft = Omit<CalendarEvent, "id">;

function defaults(): Draft {
  return {
    academicTermId: props.termId || defaultAcademicTermId(props.terms) || "",
    title: "",
    kind: 99,
    startsOn: props.today,
    endsOn: "",
    reminderDays: 7,
    audienceRoles: [],
    description: "",
    isEnabled: true,
  };
}

const form = ref<Draft>(defaults());
function open(item?: CalendarEvent) {
  if (saving.value) return;
  editingId.value = item?.id;
  form.value = item
    ? { ...item, endsOn: item.endsOn ?? "", audienceRoles: [...item.audienceRoles] }
    : defaults();
  dialogVisible.value = true;
}

async function save() {
  if (saving.value) return;
  if (!form.value.academicTermId || !form.value.title.trim() || !form.value.startsOn)
    return ElMessage.warning(t("calendar.messages.required"));
  const body = {
    ...form.value,
    title: form.value.title.trim(),
    endsOn: form.value.endsOn || null,
    description: form.value.description?.trim() || null,
  };
  saving.value = true;
  try {
    if (editingId.value)
      await http.put(`/academic-calendar/${editingId.value}`, body);
    else await http.post("/academic-calendar", body);
    ElMessage.success(t("calendar.messages.saved"));
    dialogVisible.value = false;
    emit("saved");
  } catch (error) {
    ElMessage.error(apiErrorMessage(error));
  } finally {
    saving.value = false;
  }
}

defineExpose({ open });
</script>

<template>
  <el-dialog
    v-model="dialogVisible"
    :title="editingId ? t('calendar.dialog.edit') : t('calendar.dialog.add')"
    width="620px"
    destroy-on-close
    ><el-form label-width="98px"
      ><el-form-item :label="t('calendar.form.term')" required
        ><el-select v-model="form.academicTermId"
          ><el-option
            v-for="term in terms"
            :key="term.id"
            :label="academicTermLabel(term)"
            :value="term.id" /></el-select></el-form-item
      ><el-form-item :label="t('calendar.form.name')" required
        ><el-input v-model="form.title" maxlength="120" /></el-form-item
      ><el-form-item :label="t('calendar.form.type')"
        ><el-select v-model="form.kind"
          ><el-option
            v-for="kind in kinds"
            :key="kind[0]"
            :label="kind[1]"
            :value="kind[0]" /></el-select></el-form-item
      ><el-form-item :label="t('calendar.form.range')" required
        ><el-date-picker
          v-model="form.startsOn"
          type="date"
          value-format="YYYY-MM-DD" /><span class="range-separator">{{ t('calendar.form.to') }}</span
        ><el-date-picker
          v-model="form.endsOn"
          type="date"
          value-format="YYYY-MM-DD"
          clearable /></el-form-item
      ><el-form-item :label="t('calendar.form.reminder')"
        ><el-input-number v-model="form.reminderDays" :min="0" :max="90" />
        <span class="form-hint">{{ t('calendar.form.reminderHint') }}</span></el-form-item
      ><el-form-item :label="t('calendar.form.roles')"
        ><el-checkbox-group v-model="form.audienceRoles"
          ><el-checkbox
            v-for="role in roles"
            :key="role[0]"
            :value="role[0]"
            >{{ role[1] }}</el-checkbox
          ></el-checkbox-group
        >
        <div class="form-hint">{{ t('calendar.form.rolesHint') }}</div></el-form-item
      ><el-form-item :label="t('calendar.form.description')"
        ><el-input
          v-model="form.description"
          type="textarea"
          :rows="3"
          maxlength="1000"
          show-word-limit /></el-form-item
      ><el-form-item :label="t('calendar.form.enabled')"
        ><el-switch v-model="form.isEnabled" /></el-form-item></el-form
    ><template #footer
      ><el-button @click="dialogVisible = false">{{ t('calendar.cancel') }}</el-button
      ><el-button type="primary" :loading="saving" @click="save">{{ t('calendar.save') }}</el-button></template
    ></el-dialog>
</template>

<style scoped>
.range-separator {
  padding: 0 8px;
  color:var(--muted);
}
.form-hint {
  color:var(--muted);
  font-size: 13px;
}
</style>
