<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { formatScore as number } from "../composables/useGradeCharts";
import type { CourseReport } from "../types/analytics";

defineProps<{ courseReport: CourseReport }>();
const { t } = useI18n();
</script>

<template>
  <section class="detail-grid">
    <article class="detail-card">
      <h4>{{ t("workflowBatch.scoreDistribution") }}</h4>
      <el-table :data="courseReport.distribution" size="small" stripe>
        <el-table-column
          prop="label"
          :label="t('courseStats.scoreBand')"
        />
        <el-table-column
          prop="studentCount"
          :label="t('businessLabels.count')"
          align="right"
        />
        <el-table-column
          :label="t('workflowBatch.percentage')"
          align="right"
          ><template #default="scope"
            >{{
              number(
                (scope.row.studentCount /
                  courseReport.summary.studentCount) *
                  100,
                1,
              )
            }}%</template
          ></el-table-column
        >
      </el-table>
    </article>
    <article class="detail-card">
      <h4>{{ t("workflowBatch.trendsByTerm") }}</h4>
      <el-table :data="courseReport.terms" size="small" stripe>
        <el-table-column
          prop="termName"
          :label="t('businessLabels.term')"
          min-width="110"
        />
        <el-table-column
          prop="studentCount"
          :label="t('businessLabels.count')"
          align="right"
        />
        <el-table-column :label="t('courseStats.average')" align="right"
          ><template #default="scope">{{
            number(scope.row.averageScore)
          }}</template></el-table-column
        >
        <el-table-column
          :label="t('courseStats.passRate')"
          align="right"
          ><template #default="scope"
            >{{ number(scope.row.passRate) }}%</template
          ></el-table-column
        >
      </el-table>
    </article>
    <article class="detail-card">
      <h4>{{ t("workflowBatch.studentsByCollege") }}</h4>
      <el-table :data="courseReport.studentOrigins" size="small" stripe>
        <el-table-column
          prop="collegeName"
          :label="t('businessLabels.college')"
          min-width="110"
        />
        <el-table-column
          prop="studentCount"
          :label="t('businessLabels.count')"
          align="right"
        />
        <el-table-column :label="t('courseStats.average')" align="right"
          ><template #default="scope">{{
            number(scope.row.averageScore)
          }}</template></el-table-column
        >
        <el-table-column
          :label="t('courseStats.passRate')"
          align="right"
          ><template #default="scope"
            >{{ number(scope.row.passRate) }}%</template
          ></el-table-column
        >
      </el-table>
    </article>
  </section>
  <section class="detail-card teaching-class-detail">
    <h4>{{ t("workflowBatch.teachingClassComparison") }}</h4>
    <el-table
      :data="courseReport.teachingClasses"
      size="small"
      stripe
      max-height="360"
    >
      <el-table-column
        prop="termName"
        :label="t('businessLabels.term')"
        width="110"
      />
      <el-table-column
        prop="taskNumber"
        :label="t('batchBusiness.teachingClass')"
        width="115"
      />
      <el-table-column
        prop="teacherNames"
        :label="t('batchBusiness.instructor')"
        min-width="110"
      />
      <el-table-column
        prop="studentCount"
        :label="t('businessLabels.count')"
        align="right"
        width="70"
      />
      <el-table-column
        :label="t('courseStats.average')"
        align="right"
        width="85"
        ><template #default="scope">{{
          number(scope.row.averageScore)
        }}</template></el-table-column
      >
      <el-table-column
        :label="t('workflowBatch.median')"
        align="right"
        width="85"
        ><template #default="scope">{{
          number(scope.row.medianScore)
        }}</template></el-table-column
      >
      <el-table-column
        :label="t('workflowBatch.standardDeviation')"
        align="right"
        width="85"
        ><template #default="scope">{{
          number(scope.row.standardDeviation, 2)
        }}</template></el-table-column
      >
      <el-table-column
        :label="t('courseStats.passRate')"
        align="right"
        width="85"
        ><template #default="scope"
          >{{ number(scope.row.passRate) }}%</template
        ></el-table-column
      >
      <el-table-column
        :label="t('workflowBatch.excellentRate')"
        align="right"
        width="85"
        ><template #default="scope"
          >{{ number(scope.row.excellentRate) }}%</template
        ></el-table-column
      >
    </el-table>
  </section>
</template>

<style scoped>
.detail-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 18px;
  margin-top: 18px;
}
.detail-card {
  min-width: 0;
  padding: 18px;
  background: var(--surface);
  border: 1px solid var(--line);
  border-radius: var(--radius-card);
  box-shadow: var(--shadow-card);
}
.detail-card h4 {
  margin: 0 0 14px;
  color: var(--ink);
  font-size: 15px;
}
.teaching-class-detail {
  margin-top: 18px;
}
@media (max-width: 1180px) {
  .detail-grid {
    grid-template-columns: 1fr;
  }
}
</style>
