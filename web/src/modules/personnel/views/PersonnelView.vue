<script setup lang="ts">
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import TeacherActivationDialog from '../components/TeacherActivationDialog.vue'
import ArchiveDialog from '../../../components/ArchiveDialog.vue'
import { Calendar, Document, Download, Key, Plus, Refresh, Search, Upload } from '@element-plus/icons-vue'
import NativePlaceCascader from '../../../components/NativePlaceCascader.vue'
import ChinesePostalCodeInput from '../../../components/ChinesePostalCodeInput.vue'
import { ethnicityOptions, nationalityOptions, politicalStatusOptions, specialTagOptions } from '../../../data/studentIdentityOptions'
import { usePersonnelPage } from '../composables/usePersonnelPage'

const {
  t, active, loading, importing, rows, total, dialogVisible, activation, editingId,
  archiveDialog, archiveSelection, query, form, canManage, canExport, scopedCollegeId,
  availableColleges, pageTitle, numberLabel, filteredMajors, filteredClasses, formClasses,
  genderLabels, teacherStatusLabels, studentStatusLabels, isChinese, load, resetFilters,
  downloadTemplate, openExportDialog, exportRows, chooseImportFile, handleImport,
  openCreate, openEdit, save, remove, issueStudentTicket, viewTimetable,
} = usePersonnelPage()
</script>

<template>
  <div class="page-stack">
    <section class="page-intro registry-intro">
      <div>
        <span class="section-kicker">
          {{ active === 'teachers' ? t('displayLabels.teachingStaff') : t('displayLabels.studentRoll') }}
        </span>
        <h2>{{ pageTitle }}</h2>
        <p>
          {{ t(active === 'teachers' ? 'personnel.teacherIntro' : 'personnel.studentIntro') }}
        </p>
      </div>
      <el-button v-if="canManage" type="primary" :icon="Plus" @click="openCreate">
        {{ t('personnel.addTitle', { title: pageTitle }) }}
      </el-button>
    </section>

    <section class="registry-banner" :class="{ student: active === 'students' }">
      <div>
        <span>{{ active === 'teachers' ? t('displayLabels.staffDirectory') : t('displayLabels.studentDirectory') }}</span>
        <b>{{ t(active === 'teachers' ? 'personnel.teacherHint' : 'personnel.studentHint') }}</b>
        <small>{{ t('personnel.exportHint') }}</small>
      </div>
      <div class="registry-total">
        <span>{{ t('personnel.currentResults') }}</span>
        <strong>{{ total }}</strong>
        <small>{{ t('personnel.records') }}</small>
      </div>
    </section>

    <section class="data-card">
      <div class="filter-bar">
        <el-input
          v-model="query.keyword"
          :prefix-icon="Search"
          clearable
          :placeholder="t(active === 'teachers' ? 'personnel.searchTeachers' : 'personnel.searchStudents')"
          @keyup.enter="query.page = 1; load()"
        />
        <el-select
          v-model="query.collegeId"
          :clearable="!scopedCollegeId"
          :disabled="Boolean(scopedCollegeId)"
          :placeholder="scopedCollegeId ? t('personnel.college') : t('businessLabels.allColleges')"
        >
          <el-option v-for="item in availableColleges" :key="item.id" :label="item.name" :value="item.id" />
        </el-select>
        <template v-if="active === 'students'">
          <el-select v-model="query.majorId" clearable filterable :placeholder="t('businessLabels.allMajors')">
            <el-option v-for="item in filteredMajors" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-input-number v-model="query.enrollmentYear" :min="2000" :max="2200" controls-position="right" :placeholder="t('baseData.enrollmentYear')" />
          <el-select v-model="query.classId" clearable filterable :placeholder="t('businessLabels.allClasses')">
            <el-option v-for="item in filteredClasses" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </template>
        <el-select v-model="query.isArchived" clearable :placeholder="t('courses.allArchives')">
          <el-option :label="t('archive.notArchived')" :value="false" /><el-option :label="t('appUpdates.statuses.Archived')" :value="true" />
        </el-select>
        <el-select v-model="query.status" clearable :placeholder="t('businessLabels.allStatus')">
          <el-option
            v-for="(label, value) in active === 'teachers' ? teacherStatusLabels : studentStatusLabels"
            :key="value"
            :label="label"
            :value="value"
          />
        </el-select>
        <el-button type="primary" @click="query.page = 1; load()">{{ t('businessLabels.search') }}</el-button>
        <el-button :icon="Refresh" @click="resetFilters">{{ t('businessLabels.reset') }}</el-button>
        <template v-if="canManage">
          <el-button :icon="Document" @click="downloadTemplate">{{ t('businessLabels.downloadTemplate') }}</el-button>
          <el-button :icon="Upload" :loading="importing" @click="chooseImportFile">{{ t('courses.excelImport') }}</el-button>
          <input
            ref="fileInput"
            class="visually-hidden"
            type="file"
            accept=".xlsx"
            @change="handleImport"
          />
        </template>
        <el-button v-if="canExport" :icon="Download" @click="openExportDialog">{{ t('courses.export') }}</el-button>
      </div>

      <div v-if="canManage" style="display:flex; gap:8px; flex-wrap:wrap; margin:12px 0">
        <el-button :disabled="!archiveSelection.length" @click="archiveDialog?.open(active, archiveSelection, true)">{{ t('courses.archiveMany') }}</el-button>
        <el-button :disabled="!archiveSelection.length" @click="archiveDialog?.open(active, archiveSelection, false)">{{ t('courses.restoreMany') }}</el-button>
        <span>{{ t('personnel.selected', { count: archiveSelection.length }) }}</span>
      </div>
      <el-table v-loading="loading" :data="rows" class="data-table registry-table" @selection-change="archiveSelection = $event">
        <el-table-column v-if="canManage" type="selection" width="44" />
        <el-table-column :label="t('courses.archiveStatus')" width="110"><template #default="{ row }"><el-tag :type="row.isArchived ? 'info' : 'success'">{{ t(row.isArchived ? 'personnel.archived' : 'personnel.unarchived') }}</el-tag></template></el-table-column>
        <el-table-column :label="numberLabel" width="135">
          <template #default="{ row }"><span class="registry-number">{{ active === 'teachers' ? row.teacherNumber : row.studentNumber }}</span></template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.name')" min-width="120">
          <template #default="{ row }">
            <div class="record-name">
              <b>{{ row.name }}</b>
              <span>{{ genderLabels[row.gender] }}</span>
            </div>
          </template>
        </el-table-column>
        <el-table-column v-if="active === 'teachers'" prop="collegeName" :label="t('personnel.college')" min-width="150" />
        <el-table-column v-if="active === 'teachers'" prop="title" :label="t('businessLabels.title')" width="110">
          <template #default="{ row }">{{ row.title || '—' }}</template>
        </el-table-column>
        <el-table-column v-if="active === 'teachers'" :label="t('personnel.teacherType')" width="105">
          <template #default="{ row }">{{ t(row.isExternal ? 'personnel.external' : 'personnel.internal') }}</template>
        </el-table-column>
        <el-table-column v-if="active === 'students'" prop="className" :label="t('businessLabels.administrativeClass')" min-width="155" />
        <el-table-column v-if="active === 'students'" prop="majorName" :label="t('businessLabels.major')" min-width="170" />
        <el-table-column v-if="active === 'students'" prop="enrollmentYear" :label="t('baseData.enrollmentYear')" width="105" />
        <el-table-column v-if="active === 'students'" :label="t('studentProfile.dormitory')" min-width="180">
          <template #default="{ row }">
            <div v-if="row.dormitoryBuildingName" class="record-name">
              <b>{{ row.dormitoryBuildingName }} · {{ row.dormitoryRoomNumber }}</b>
              <span>{{ row.dormitoryBedNumber ? t('personnel.bedOccupancy', { bed: row.dormitoryBedNumber, count: row.dormitoryOccupantCount, capacity: row.dormitoryCapacity }) : t('personnel.dormOccupancy', { count: row.dormitoryOccupantCount, capacity: row.dormitoryCapacity }) }}</span>
            </div>
            <span v-else>{{ t('baseData.unassigned') }}</span>
          </template>
        </el-table-column>
        <el-table-column v-if="active === 'students'" :label="t('personnel.totalCredits')" width="95">
          <template #default="{ row }">{{ row.totalCredits ?? 0 }}</template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="95">
          <template #default="{ row }">
            <span class="table-status" :class="{ off: row.status !== 'Active' }">
              {{ (active === 'teachers' ? teacherStatusLabels : studentStatusLabels)[row.status] }}
            </span>
          </template>
        </el-table-column>
        <el-table-column :label="t('auth.account.username')" width="105">
          <template #default="{ row }">
            <span class="table-status" :class="{ off: !row.userId }">
              {{ t(row.userId ? 'personnel.activated' : 'personnel.notActivated') }}
            </span>
          </template>
        </el-table-column>
        <el-table-column :label="t('teacherRoster.contact')" min-width="170">
          <template #default="{ row }">{{ row.phone || row.email || '—' }}</template>
        </el-table-column>
        <el-table-column
          v-if="canManage"
          :label="t('businessLabels.actions')"
          :width="active === 'teachers' ? 400 : 260"
          fixed="right"
        >
          <template #default="{ row }">
            <el-button v-if="active === 'students' && !row.userId" link type="success" :icon="Key"
              :disabled="row.status !== 'Active' || row.isArchived" @click="issueStudentTicket(row)">
              {{ t('auth.activation.issueTicket') }}
            </el-button>
            <el-button
              v-if="active === 'teachers' && !row.userId"
              link
              type="success"
              :icon="Key"
              :disabled="row.status !== 'Active'"
              @click="activation?.open({ id: row.id, name: row.name, teacherNumber: row.teacherNumber })"
            >
              {{ t('personnel.activateAccount') }}
            </el-button>
            <el-button
              v-if="active === 'teachers'"
              link
              type="warning"
              :icon="Calendar"
              :disabled="row.status !== 'Active'"
              @click="viewTimetable(row)"
            >
              {{ t('personnel.timetable') }}
            </el-button>
            <el-button link type="warning" @click="archiveDialog?.open(active, [{ id: row.id }], !row.isArchived)">{{ t(row.isArchived ? 'personnel.restore' : 'personnel.archive') }}</el-button>
            <el-button link @click="archiveDialog?.showHistory(active, row.id)">{{ t('courses.archiveHistory') }}</el-button>
            <el-button link type="primary" :disabled="row.isArchived" @click="openEdit(row)">{{ t('businessLabels.edit') }}</el-button>
            <el-button link type="danger" :disabled="row.isArchived" @click="remove(row)">{{ t('businessLabels.delete') }}</el-button>
          </template>
        </el-table-column>
        <template #empty><el-empty :description="t('personnel.empty')" /></template>
      </el-table>

      <div class="pagination-bar">
        <span>{{ t('personnel.total', { count: total }) }}</span>
        <el-pagination
          v-model:current-page="query.page"
          :page-size="query.pageSize"
          :total="total"
          layout="prev, pager, next"
          @current-change="load"
        />
      </div>
    </section>

    <el-dialog v-model="dialogVisible" :title="t(editingId ? 'personnel.editTitle' : 'personnel.addTitle', { title: pageTitle })" width="min(860px, 94vw)">
      <el-form label-position="top" class="entity-form">
        <template v-if="active === 'teachers'">
          <div class="form-grid">
            <el-form-item :label="t('businessLabels.employeeNumber')" required><el-input v-model="form.teacherNumber" /></el-form-item>
            <el-form-item :label="t('businessLabels.name')" required><el-input v-model="form.name" /></el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('personnel.college')" required>
              <el-select v-model="form.collegeId">
                <el-option v-for="item in availableColleges" :key="item.id" :label="item.name" :value="item.id" />
              </el-select>
            </el-form-item>
            <el-form-item :label="t('businessLabels.title')"><el-input v-model="form.title" :placeholder="t('personnel.titlePlaceholder')" /></el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('businessLabels.gender')">
              <el-select v-model="form.gender">
                <el-option v-for="(label, value) in genderLabels" :key="value" :label="label" :value="value" />
              </el-select>
            </el-form-item>
            <el-form-item :label="t('personnel.employmentStatus')">
              <el-select v-model="form.status">
                <el-option v-for="(label, value) in teacherStatusLabels" :key="value" :label="label" :value="value" />
              </el-select>
            </el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('personnel.hireDate')"><el-date-picker v-model="form.hireDate" value-format="YYYY-MM-DD" /></el-form-item>
            <el-form-item :label="t('personnel.teacherType')"><el-switch v-model="form.isExternal" :active-text="t('personnel.external')" :inactive-text="t('personnel.internal')" /></el-form-item>
          </div>
        </template>
        <template v-else>
          <div class="form-grid">
            <el-form-item :label="t('businessLabels.studentNumber')" required><el-input v-model="form.studentNumber" /></el-form-item>
            <el-form-item :label="t('businessLabels.name')" required><el-input v-model="form.name" /></el-form-item>
          </div>
          <el-form-item :label="t('businessLabels.administrativeClass')" required>
            <el-select v-model="form.administrativeClassId" filterable :disabled="Boolean(editingId)">
              <el-option
                v-for="item in formClasses"
                :key="item.id"
                :label="`${item.collegeName} · ${item.majorName} · ${item.name}`"
                :value="item.id"
              />
            </el-select>
          </el-form-item>
          <div class="form-grid">
            <el-form-item :label="t('baseData.enrollmentYear')"><el-input-number v-model="form.enrollmentYear" :min="2000" :max="2200" /></el-form-item>
            <el-form-item :label="t('personnel.enrollmentDate')"><el-date-picker v-model="form.enrollmentDate" value-format="YYYY-MM-DD" /></el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('businessLabels.gender')">
              <el-select v-model="form.gender">
                <el-option v-for="(label, value) in genderLabels" :key="value" :label="label" :value="value" />
              </el-select>
            </el-form-item>
            <el-form-item :label="t('personnel.studentStatus')">
              <el-select v-model="form.status" :disabled="Boolean(editingId)">
                <el-option v-for="(label, value) in studentStatusLabels" :key="value" :label="label" :value="value" />
              </el-select>
            </el-form-item>
          </div>
          <el-alert v-if="editingId" :title="t('statusChangeImpact.registryGuard')" type="info" :closable="false" show-icon />
          <el-divider content-position="left">{{ t('studentProfile.dormitory') }}</el-divider>
          <div v-if="form.dormitoryBuildingName" class="form-grid">
            <el-form-item :label="t('personnel.dormRoom')"><el-input :model-value="`${form.dormitoryBuildingName} · ${form.dormitoryRoomNumber}`" disabled /></el-form-item>
            <el-form-item :label="t('personnel.bedCapacity')"><el-input :model-value="t('personnel.dormInfo', { bed: form.dormitoryBedNumber || t('personnel.noBed'), count: form.dormitoryOccupantCount, capacity: form.dormitoryCapacity })" disabled /></el-form-item>
          </div>
          <el-alert v-else :title="t('personnel.noDorm')" :description="t('personnel.dormHint')" type="info" :closable="false" show-icon />
          <el-form-item :label="t('studentProfile.birthDate')"><el-date-picker v-model="form.dateOfBirth" value-format="YYYY-MM-DD" /></el-form-item>
          <el-divider content-position="left">{{ t('personnel.profile') }}</el-divider>
          <div class="form-grid">
            <el-form-item :label="t('studentProfile.englishName')"><el-input v-model="form.englishName" /></el-form-item>
            <el-form-item :label="t('studentProfile.idNumber')"><el-input v-model="form.idCardNumber" /></el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('studentProfile.nationality')"><el-select v-model="form.nationality" filterable :placeholder="t('studentProfile.selectNationality')"><el-option v-for="option in nationalityOptions" :key="option.value" :label="t(option.labelKey)" :value="option.value" /></el-select></el-form-item>
            <el-form-item :label="t('studentProfile.ethnicity')"><el-select v-model="form.ethnicity" filterable clearable :disabled="!isChinese()" :placeholder="t('studentProfile.selectEthnicity')"><el-option v-for="option in ethnicityOptions" :key="option.value" :label="t(option.labelKey)" :value="option.value" /></el-select></el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('studentProfile.politicalStatus')"><el-select v-model="form.politicalStatus" filterable clearable :disabled="!isChinese()" :placeholder="t('studentProfile.selectPoliticalStatus')"><el-option v-for="option in politicalStatusOptions" :key="option.value" :label="t(option.labelKey)" :value="option.value" /></el-select></el-form-item>
            <el-form-item :label="t('studentProfile.nativePlace')"><NativePlaceCascader v-model="form.nativePlace" :disabled="!isChinese()" /></el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('studentProfile.householdAddress')"><el-input v-model="form.householdAddress" /></el-form-item>
            <el-form-item :label="t('studentProfile.currentAddress')"><el-input v-model="form.currentAddress" /></el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('studentProfile.postalCode')"><ChinesePostalCodeInput v-model="form.postalCode" v-model:native-place="form.nativePlace" :linked="isChinese()" /></el-form-item>
            <el-form-item :label="t('studentProfile.weChat')"><el-input v-model="form.weChat" /></el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('displayLabels.qq')"><el-input v-model="form.qq" /></el-form-item>
            <el-form-item :label="t('studentProfile.emergencyContact')"><el-input v-model="form.emergencyContactName" /></el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('studentProfile.relationship')"><el-input v-model="form.emergencyContactRelationship" /></el-form-item>
            <el-form-item :label="t('studentProfile.emergencyPhone')"><el-input v-model="form.emergencyContactPhone" /></el-form-item>
          </div>
          <el-form-item :label="t('personnel.specialTags')">
            <el-select v-model="form.specialTags" multiple filterable :placeholder="t('studentProfile.selectSpecialTag')">
              <el-option v-for="option in specialTagOptions" :key="option.value" :label="t(option.labelKey)" :value="option.value" />
            </el-select>
          </el-form-item>
          <el-form-item :label="t('studentProfile.specialNeeds')"><el-input v-model="form.specialNeeds" type="textarea" :rows="3" /></el-form-item>
          <el-form-item :label="t('studentProfile.biography')"><el-input v-model="form.biography" type="textarea" :rows="3" /></el-form-item>
        </template>
        <div class="form-grid">
          <el-form-item :label="t('businessLabels.phone')"><el-input v-model="form.phone" /></el-form-item>
          <el-form-item :label="t('businessLabels.email')"><el-input v-model="form.email" /></el-form-item>
        </div>
        <el-form-item :label="t('businessLabels.notes')"><el-input v-model="form.notes" type="textarea" :rows="3" /></el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">{{ t('businessLabels.cancel') }}</el-button>
        <el-button type="primary" @click="save">{{ t('personnel.saveRecord') }}</el-button>
      </template>
    </el-dialog>

    <TeacherActivationDialog v-if="active === 'teachers' && canManage" ref="activation" @activated="load" />
  </div>
<ArchiveDialog ref="archiveDialog" @changed="load()" />
  <CustomExportDialog ref="exportDialog" @export="exportRows" />
</template>
