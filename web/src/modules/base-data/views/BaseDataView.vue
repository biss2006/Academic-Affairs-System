<script setup lang="ts">
import TermSetup from '../components/TermSetup.vue'
import ArchiveDialog from '../../../components/ArchiveDialog.vue'
import CustomExportDialog from '../../../components/CustomExportDialog.vue'
import ClassroomFields from '../components/ClassroomFields.vue'
import { Document, Download, Plus, Refresh, Search, Upload } from '@element-plus/icons-vue'
import { academicTermRowClass } from '../../../utils/academicTerms'
import { useBaseDataPage } from '../composables/useBaseDataPage'

const {
  t, group, tabs, active, rows, loading, importing, dialogVisible, editingId, keyword,
  archiveDialog, archiveSelection, archiveFilter, references, form, listFilters, title, canManage,
  filteredRows, filteredMajors, filteredBuildings, currentPage, pageSize, total, serverPaged,
  pagedRows, venueNatureOptions, venueNatureLabel, load, changeTab, downloadTemplate,
  openExportDialog, exportRows, chooseImportFile, handleImport, openCreate, openEdit, save, remove,
  termTableRowClass, setCurrentTerm, toggleTermArchive,
} = useBaseDataPage()
</script>

<template>
  <div class="page-stack">
    <section class="page-intro">
      <div>
        <span class="section-kicker">{{ group.kicker }}</span>
        <h2>{{ group.title }}</h2>
        <p>{{ group.description }}</p>
      </div>
      <div class="page-actions">
        <TermSetup v-if="canManage && active === 'terms'" :terms="rows" @create="openCreate" />
        <el-button v-if="canManage" type="primary" :icon="Plus" @click="openCreate">
          {{ t('baseData.addTitle', { title }) }}
        </el-button>
      </div>
    </section>

    <section class="data-card">
      <nav
        v-if="tabs.length > 1"
        class="data-tabs"
        :style="{ '--tab-count': tabs.length }"
        :aria-label="t('baseData.tabsAria')"
      >
        <button
          v-for="tab in tabs"
          :key="tab.key"
          type="button"
          :class="{ active: active === tab.key }"
          @click="active = tab.key; changeTab()"
        >
          <b>{{ tab.label }}</b>
          <span>{{ tab.hint }}</span>
        </button>
      </nav>

      <div class="table-toolbar base-data-toolbar">
        <el-select v-if="active === 'terms'" v-model="archiveFilter" clearable :placeholder="t('baseData.allArchive')"><el-option :label="t('baseData.unarchived')" :value="false" /><el-option :label="t('baseData.archived')" :value="true" /></el-select>
        <el-input v-model="keyword" :prefix-icon="Search" clearable :placeholder="t('baseData.search')" />
        <template v-if="active === 'classes'">
          <el-select v-model="listFilters.collegeId" clearable :placeholder="t('businessLabels.allColleges')" @change="() => { listFilters.majorId = undefined; load() }">
            <el-option v-for="item in references.colleges" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-select v-model="listFilters.majorId" clearable filterable :placeholder="t('businessLabels.allMajors')" @change="load()">
            <el-option v-for="item in filteredMajors" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-input-number v-model="listFilters.grade" :min="1900" :max="2200" controls-position="right" :placeholder="t('baseData.enrollmentYear')" @change="load()" />
        </template>
        <template v-else-if="active === 'classrooms'">
          <el-select v-model="listFilters.campusId" clearable :placeholder="t('baseData.allCampuses')" @change="() => { listFilters.buildingId = undefined; load() }">
            <el-option v-for="item in references.campuses" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-select v-model="listFilters.buildingId" clearable filterable :placeholder="t('baseData.allBuildings')" @change="load()">
            <el-option v-for="item in filteredBuildings" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
          <el-select v-model="listFilters.teachingVenueNature" clearable :placeholder="t('baseData.venueNature')" @change="load()">
            <el-option v-for="item in venueNatureOptions" :key="item.value" :label="item.label" :value="item.value" />
          </el-select>
          <el-input-number v-model="listFilters.minimumCapacity" :min="1" controls-position="right" :placeholder="t('baseData.minimumCapacity')" @change="load()" />
        </template>
        <el-select v-if="serverPaged" v-model="listFilters.isEnabled" clearable :placeholder="t('businessLabels.allStatus')" @change="load()">
          <el-option :label="t('businessLabels.enabled')" :value="true" />
          <el-option :label="t('baseData.disabled')" :value="false" />
        </el-select>
        <el-button :icon="Search" @click="load()">{{ t('businessLabels.search') }}</el-button>
        <el-button :icon="Refresh" @click="() => load(false)">{{ t('businessLabels.refresh') }}</el-button>
        <template v-if="canManage">
          <el-button :icon="Document" @click="downloadTemplate">{{ t('businessLabels.downloadTemplate') }}</el-button>
          <el-button :icon="Upload" :loading="importing" @click="chooseImportFile">{{ t('baseData.excelImport') }}</el-button>
          <el-button :icon="Download" @click="openExportDialog">{{ t('baseData.export') }}</el-button>
          <input
            ref="fileInput"
            class="visually-hidden"
            type="file"
            accept=".xlsx"
            @change="handleImport"
          />
        </template>
        <span>{{ t('baseData.total', { count: serverPaged ? total : filteredRows.length }) }}</span>
      </div>

      <el-alert
        v-if="active === 'terms'"
        class="term-policy-note"
        type="info"
        :closable="false"
        show-icon
        :title="t('baseData.switchHint')"
      />

      <div v-if="active === 'terms' && canManage" style="display:flex; gap:8px; flex-wrap:wrap; margin:12px 0">
        <el-select v-model="archiveSelection" multiple collapse-tags :placeholder="t('baseData.selectTerms')" style="width:260px">
          <el-option v-for="term in pagedRows" :key="term.id" :value="term.id" :label="term.name" />
        </el-select>
        <el-button :disabled="!archiveSelection.length" @click="archiveDialog?.open('terms', archiveSelection.map(id => ({ id })), true)">{{ t('baseData.archiveMany') }}</el-button>
        <el-button :disabled="!archiveSelection.length" @click="archiveDialog?.open('terms', archiveSelection.map(id => ({ id })), false)">{{ t('baseData.restoreMany') }}</el-button>
      </div>
      <div v-if="active === 'terms'" class="term-mobile-list">
        <article
          v-for="row in pagedRows"
          :key="row.id"
          :class="academicTermRowClass(row)"
        >
          <header>
            <div>
              <span>{{ row.code }}</span>
              <h3>{{ row.name }}</h3>
              <p>{{ row.academicYear }}</p>
            </div>
            <el-tag v-if="row.isCurrent" type="success">{{ t('baseData.current') }}</el-tag>
            <el-tag v-else-if="row.isArchived" type="info">{{ t('baseData.archived') }}</el-tag>
            <span v-else class="term-history-label">{{ t('baseData.historical') }}</span>
          </header>
          <footer v-if="canManage">
            <el-button
              v-if="!row.isCurrent && !row.isArchived"
              size="small"
              type="success"
              plain
              @click="setCurrentTerm(row)"
            >{{ t('baseData.setCurrent') }}</el-button>
            <el-button
              v-if="!row.isCurrent"
              size="small"
              :type="row.isArchived ? 'primary' : 'warning'"
              plain
              @click="toggleTermArchive(row)"
            >{{ row.isArchived ? t('baseData.unarchive') : t('baseData.archive') }}</el-button>
            <el-button size="small" @click="archiveDialog?.showHistory('terms', row.id)">{{ t('baseData.archiveHistory') }}</el-button>
            <el-button size="small" :disabled="row.isArchived" @click="openEdit(row)">{{ t('businessLabels.edit') }}</el-button>
            <el-button
              v-if="!row.isCurrent"
              size="small"
              type="danger"
              plain
              :disabled="active === 'terms' && row.isArchived" @click="remove(row)"
            >{{ t('businessLabels.delete') }}</el-button>
          </footer>
        </article>
      </div>

      <el-table
        v-loading="loading"
        :data="pagedRows"
        :row-class-name="termTableRowClass"
        class="data-table"
        :class="{ 'term-desktop-table': active === 'terms' }"
      >
        <el-table-column v-if="active === 'terms' && canManage" :label="t('baseData.archiveHistory')" width="110"><template #default="{ row }"><el-button link @click="archiveDialog?.showHistory('terms', row.id)">{{ t('baseData.viewHistory') }}</el-button></template></el-table-column>
        <el-table-column prop="code" :label="t('baseData.code')" min-width="130" />
        <el-table-column prop="name" :label="t('baseData.name')" min-width="180" />
        <el-table-column v-if="active === 'colleges'" prop="campusName" :label="t('baseData.parentCampus')" min-width="140" />
        <el-table-column v-if="active === 'majors'" prop="collegeName" :label="t('baseData.parentCollege')" min-width="150" />
        <el-table-column v-if="active === 'majors'" prop="degreeType" :label="t('baseData.degreeType')" min-width="120" />
        <el-table-column v-if="active === 'classes'" prop="majorName" :label="t('baseData.parentMajor')" min-width="170" />
        <el-table-column v-if="active === 'classes'" prop="grade" :label="t('businessLabels.grade')" width="90" />
        <el-table-column v-if="active === 'classes'" prop="counselorName" :label="t('baseData.counselor')" min-width="120">
          <template #default="{ row }">{{ row.counselorName || t('baseData.unassigned') }}</template>
        </el-table-column>
        <el-table-column v-if="active === 'terms'" prop="academicYear" :label="t('baseData.academicYear')" width="120" />
        <el-table-column v-if="active === 'terms'" :label="t('baseData.operationalStatus')" width="120">
          <template #default="{ row }">
            <el-tag v-if="row.isCurrent" type="success">{{ t('baseData.current') }}</el-tag>
            <el-tag v-else-if="row.isArchived" type="info">{{ t('baseData.archived') }}</el-tag>
            <span v-else>{{ t('baseData.historical') }}</span>
          </template>
        </el-table-column>
        <el-table-column v-if="active === 'buildings'" prop="campusName" :label="t('baseData.parentCampus')" min-width="140" />
        <el-table-column v-if="active === 'classrooms'" prop="buildingName" :label="t('businessLabels.building')" min-width="130" />
        <el-table-column v-if="active === 'classrooms'" prop="floor" :label="t('baseData.floor')" width="80"><template #default="{ row }">{{ t('baseData.floorNumber', { floor: row.floor }) }}</template></el-table-column>
        <el-table-column v-if="active === 'classrooms'" prop="capacity" :label="t('businessLabels.capacity')" width="90" />
        <el-table-column v-if="active === 'classrooms'" :label="t('baseData.venueNature')" min-width="180">
          <template #default="{ row }">{{ venueNatureLabel(row.teachingVenueNature) }}</template>
        </el-table-column>
        <el-table-column :label="t('businessLabels.status')" width="90">
          <template #default="{ row }">
            <span class="table-status" :class="{ off: !row.isEnabled }">{{ row.isEnabled ? t('baseData.enabled') : t('baseData.disabled') }}</span>
          </template>
        </el-table-column>
        <el-table-column
          v-if="canManage"
          :label="t('businessLabels.actions')"
          :width="active === 'terms' ? 280 : 150"
          fixed="right"
        >
          <template #default="{ row }">
            <template v-if="active === 'terms'">
              <el-button
                v-if="!row.isCurrent && !row.isArchived"
                link
                type="success"
                @click="setCurrentTerm(row)"
              >{{ t('baseData.setCurrent') }}</el-button>
              <el-button
                v-if="!row.isCurrent"
                link
                :type="row.isArchived ? 'primary' : 'warning'"
                @click="toggleTermArchive(row)"
              >{{ row.isArchived ? t('baseData.unarchive') : t('baseData.archive') }}</el-button>
            </template>
            <el-button link type="primary" :disabled="active === 'terms' && row.isArchived" @click="openEdit(row)">{{ t('businessLabels.edit') }}</el-button>
            <el-button
              v-if="active !== 'terms' || !row.isCurrent"
              link
              type="danger"
              :disabled="active === 'terms' && row.isArchived" @click="remove(row)"
            >{{ t('businessLabels.delete') }}</el-button>
          </template>
        </el-table-column>
        <template #empty><el-empty :description="t('baseData.empty')" /></template>
      </el-table>
      <el-pagination
        v-if="(serverPaged ? total : filteredRows.length) > pageSize"
        v-model:current-page="currentPage"
        v-model:page-size="pageSize"
        class="table-pagination"
        layout="total, sizes, prev, pager, next"
        :page-sizes="[20, 50, 100]"
        :total="serverPaged ? total : filteredRows.length"
        @current-change="() => { if (serverPaged) void load(false) }"
        @size-change="() => { if (serverPaged) void load(true) }"
      />
    </section>

    <el-dialog v-model="dialogVisible" :title="t(editingId ? 'baseData.editTitle' : 'baseData.addTitle', { title })" width="560px">
      <el-form label-position="top" class="entity-form">
        <div class="form-grid">
          <el-form-item :label="t('baseData.code')" required><el-input v-model="form.code" :placeholder="t('baseData.unique')" /></el-form-item>
          <el-form-item :label="t('baseData.name')" required><el-input v-model="form.name" /></el-form-item>
        </div>
        <el-form-item v-if="active === 'campuses'" :label="t('baseData.address')">
          <el-input v-model="form.description" />
        </el-form-item>
        <el-form-item v-if="active === 'colleges' || active === 'buildings'" :label="t('baseData.parentCampus')">
          <el-select v-model="form.campusId" clearable>
            <el-option v-for="item in references.campuses" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <el-form-item v-if="active === 'colleges'" :label="t('baseData.shortName')"><el-input v-model="form.shortName" /></el-form-item>
        <el-form-item v-if="active === 'majors'" :label="t('baseData.parentCollege')" required>
          <el-select v-model="form.collegeId">
            <el-option v-for="item in references.colleges" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <div v-if="active === 'majors'" class="form-grid">
          <el-form-item :label="t('baseData.degreeType')"><el-input v-model="form.degreeType" /></el-form-item>
          <el-form-item :label="t('baseData.schoolingYears')"><el-input-number v-model="form.schoolingYears" :min="1" :max="8" /></el-form-item>
        </div>
        <el-form-item v-if="active === 'classes'" :label="t('baseData.parentMajor')" required>
          <el-select v-model="form.majorId" filterable>
            <el-option v-for="item in references.majors" :key="item.id" :label="item.name" :value="item.id" />
          </el-select>
        </el-form-item>
        <div v-if="active === 'classes'" class="form-grid">
          <el-form-item :label="t('businessLabels.grade')"><el-input-number v-model="form.grade" :min="2000" :max="2200" /></el-form-item>
          <el-form-item :label="t('baseData.counselorAccount')">
            <el-select v-model="form.counselorUserId" clearable filterable>
              <el-option
                v-for="item in references.counselors"
                :key="item.id"
                :label="`${item.displayName}${item.staffNumber ? ` · ${item.staffNumber}` : ''}`"
                :value="item.id"
              />
            </el-select>
          </el-form-item>
        </div>
        <template v-if="active === 'terms'">
          <div class="form-grid">
            <el-form-item :label="t('baseData.academicYear')"><el-input v-model="form.academicYear" /></el-form-item>
            <el-form-item :label="t('baseData.season')">
              <el-select v-model="form.season">
                <el-option :label="t('baseData.autumn')" value="Autumn" />
                <el-option :label="t('baseData.spring')" value="Spring" />
                <el-option :label="t('baseData.summer')" value="Summer" />
              </el-select>
            </el-form-item>
          </div>
          <div class="form-grid">
            <el-form-item :label="t('businessLabels.startDate')"><el-date-picker v-model="form.startDate" value-format="YYYY-MM-DD" /></el-form-item>
            <el-form-item :label="t('businessLabels.endDate')"><el-date-picker v-model="form.endDate" value-format="YYYY-MM-DD" /></el-form-item>
          </div>
          <el-form-item>
            <el-checkbox v-model="form.isCurrent" :disabled="form.isArchived">
              {{ t('baseData.setCurrentTerm') }}
            </el-checkbox>
            <span v-if="form.isArchived" class="field-help">{{ t('baseData.unarchiveFirst') }}</span>
          </el-form-item>
        </template>
        <ClassroomFields
          v-if="active === 'classrooms'"
          v-model:building-id="form.buildingId"
          v-model:capacity="form.capacity"
          v-model:floor="form.floor"
          v-model:room-type="form.roomType"
          v-model:equipment="form.equipment"
          v-model:teaching-venue-natures="form.teachingVenueNatures"
          :buildings="references.buildings"
          :venue-nature-options="venueNatureOptions"
        />
        <div class="form-grid compact">
          <el-form-item :label="t('baseData.sort')"><el-input-number v-model="form.sortOrder" :min="0" /></el-form-item>
          <el-form-item :label="t('businessLabels.status')"><el-switch v-model="form.isEnabled" :active-text="t('businessLabels.enabled')" :inactive-text="t('baseData.disabled')" /></el-form-item>
        </div>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">{{ t('businessLabels.cancel') }}</el-button>
        <el-button type="primary" @click="save">{{ t('businessLabels.save') }}</el-button>
      </template>
    </el-dialog>
  </div>
<CustomExportDialog ref="exportDialog" @export="exportRows" />
<ArchiveDialog ref="archiveDialog" @changed="archiveSelection = []; load()" />
</template>
