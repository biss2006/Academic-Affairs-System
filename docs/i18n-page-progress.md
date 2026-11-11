> 本文件中的 65 页面统计为 2026-11-03 左右的历史静态扫描快照，并非当前进度；运行下方脚本重新生成后再用于评估。

# 前端页面 i18n 进度

此表按 `web/src/views` 下的 Vue 页面文件整理，是静态扫描快照，不代表完整翻译或验收。
使用 `cd web && node scripts/i18n-progress.mjs` 可重新生成表格；更新此文件时同时核对实际界面和相关接口。

此前检出中文的 22 个页面的保留项和核对结论见 [页面中文字符串核对记录](i18n-page-review.md)。

共 65 个页面：模板仍检出中文 0 个；模板未检出、脚本字符串仍需核对 17 个；模板与脚本字符串均未检出 48 个。

- “模板中文行”统计去除 HTML 注释后，包含汉字的模板行数；一行可能包含多个文案，也可能是业务数据或条件表达式。
- “脚本中文字符串行”统计 TypeScript 字符串和模板字符串中包含汉字的行数，不包括普通注释；其中可能是可编辑默认值、协议兼容映射或其他非界面文本。
- 零并不证明页面已完成：共享组件、服务端返回的标签和错误、图表、导出内容、日期格式及真实语言切换仍需单独检查。
- 按页面逐个核对并翻译；若该页面实际显示的固定文案由后端生成，再定位对应接口和消费者，兼顾兼容性后修改。用户数据、持久化值和协议标识不得直接翻译。

| 页面文件 | 状态 | 模板中文行 | 脚本中文字符串行 |
| --- | --- | ---: | ---: |
| [AcademicCalendarView.vue](../web/src/views/AcademicCalendarView.vue) | 未检出中文，待验收 | 0 | 0 |
| [AcademicOverviewView.vue](../web/src/views/AcademicOverviewView.vue) | 未检出中文，待验收 | 0 | 0 |
| [AcademicPlanningView.vue](../web/src/views/AcademicPlanningView.vue) | 模板未检出，脚本待核对 | 0 | 4 |
| [AccountActivationView.vue](../web/src/views/AccountActivationView.vue) | 未检出中文，待验收 | 0 | 0 |
| [AccountView.vue](../web/src/views/AccountView.vue) | 未检出中文，待验收 | 0 | 0 |
| [ApprovalCenterView.vue](../web/src/views/ApprovalCenterView.vue) | 模板未检出，脚本待核对 | 0 | 1 |
| [BaseDataView.vue](../web/src/views/BaseDataView.vue) | 模板未检出，脚本待核对 | 0 | 2 |
| [CampusRegistrationsView.vue](../web/src/views/CampusRegistrationsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [CampusWalletManagementView.vue](../web/src/views/CampusWalletManagementView.vue) | 未检出中文，待验收 | 0 | 0 |
| [ClassroomRepairReportView.vue](../web/src/views/ClassroomRepairReportView.vue) | 未检出中文，待验收 | 0 | 0 |
| [ClassroomRepairsView.vue](../web/src/views/ClassroomRepairsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [ClassroomReservationsView.vue](../web/src/views/ClassroomReservationsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [ComprehensiveAssessmentsView.vue](../web/src/views/ComprehensiveAssessmentsView.vue) | 模板未检出，脚本待核对 | 0 | 13 |
| [CourseAdjustmentsView.vue](../web/src/views/CourseAdjustmentsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [CourseEnrollmentManagementView.vue](../web/src/views/CourseEnrollmentManagementView.vue) | 未检出中文，待验收 | 0 | 0 |
| [CourseEquivalencyRulesView.vue](../web/src/views/CourseEquivalencyRulesView.vue) | 未检出中文，待验收 | 0 | 0 |
| [CourseGradeStatisticsView.vue](../web/src/views/CourseGradeStatisticsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [CourseSelectionView.vue](../web/src/views/CourseSelectionView.vue) | 未检出中文，待验收 | 0 | 0 |
| [CoursesView.vue](../web/src/views/CoursesView.vue) | 未检出中文，待验收 | 0 | 0 |
| [CurriculumView.vue](../web/src/views/CurriculumView.vue) | 模板未检出，脚本待核对 | 0 | 2 |
| [DashboardView.vue](../web/src/views/DashboardView.vue) | 未检出中文，待验收 | 0 | 0 |
| [DataQualityView.vue](../web/src/views/DataQualityView.vue) | 未检出中文，待验收 | 0 | 0 |
| [DegreeAwardsView.vue](../web/src/views/DegreeAwardsView.vue) | 模板未检出，脚本待核对 | 0 | 2 |
| [DormitoryHygieneView.vue](../web/src/views/DormitoryHygieneView.vue) | 模板未检出，脚本待核对 | 0 | 2 |
| [EvaluationView.vue](../web/src/views/EvaluationView.vue) | 模板未检出，脚本待核对 | 0 | 4 |
| [EventAnalyticsView.vue](../web/src/views/EventAnalyticsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [ExamsView.vue](../web/src/views/ExamsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [ExperimentGradesView.vue](../web/src/views/ExperimentGradesView.vue) | 模板未检出，脚本待核对 | 0 | 4 |
| [ExperimentsView.vue](../web/src/views/ExperimentsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [FreeClassroomsView.vue](../web/src/views/FreeClassroomsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [GradeAnalyticsView.vue](../web/src/views/GradeAnalyticsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [GradesView.vue](../web/src/views/GradesView.vue) | 模板未检出，脚本待核对 | 0 | 3 |
| [GraduationAuditsView.vue](../web/src/views/GraduationAuditsView.vue) | 模板未检出，脚本待核对 | 0 | 1 |
| [GraduationClearanceView.vue](../web/src/views/GraduationClearanceView.vue) | 模板未检出，脚本待核对 | 0 | 6 |
| [LoginView.vue](../web/src/views/LoginView.vue) | 未检出中文，待验收 | 0 | 0 |
| [MakeupExamsView.vue](../web/src/views/MakeupExamsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [NotificationCenterView.vue](../web/src/views/NotificationCenterView.vue) | 未检出中文，待验收 | 0 | 0 |
| [OfficialDocumentVerifyView.vue](../web/src/views/OfficialDocumentVerifyView.vue) | 未检出中文，待验收 | 0 | 0 |
| [OfficialDocumentsView.vue](../web/src/views/OfficialDocumentsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [OperationsConsoleView.vue](../web/src/views/OperationsConsoleView.vue) | 未检出中文，待验收 | 0 | 0 |
| [OtherExamsView.vue](../web/src/views/OtherExamsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [PersonnelView.vue](../web/src/views/PersonnelView.vue) | 模板未检出，脚本待核对 | 0 | 4 |
| [PhysicalFitnessView.vue](../web/src/views/PhysicalFitnessView.vue) | 未检出中文，待验收 | 0 | 0 |
| [PluginsView.vue](../web/src/views/PluginsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [SchedulesView.vue](../web/src/views/SchedulesView.vue) | 模板未检出，脚本待核对 | 0 | 3 |
| [SsoBindView.vue](../web/src/views/SsoBindView.vue) | 未检出中文，待验收 | 0 | 0 |
| [SsoCallbackView.vue](../web/src/views/SsoCallbackView.vue) | 未检出中文，待验收 | 0 | 0 |
| [StatisticsView.vue](../web/src/views/StatisticsView.vue) | 未检出中文，待验收 | 0 | 0 |
| [StudentAttendanceView.vue](../web/src/views/StudentAttendanceView.vue) | 未检出中文，待验收 | 0 | 0 |
| [StudentCurriculumView.vue](../web/src/views/StudentCurriculumView.vue) | 未检出中文，待验收 | 0 | 0 |
| [StudentDashboardView.vue](../web/src/views/StudentDashboardView.vue) | 未检出中文，待验收 | 0 | 0 |
| [StudentProfileView.vue](../web/src/views/StudentProfileView.vue) | 模板未检出，脚本待核对 | 0 | 3 |
| [StudentStatusChangesView.vue](../web/src/views/StudentStatusChangesView.vue) | 未检出中文，待验收 | 0 | 0 |
| [TeacherAttendanceView.vue](../web/src/views/TeacherAttendanceView.vue) | 未检出中文，待验收 | 0 | 0 |
| [TeacherDashboardView.vue](../web/src/views/TeacherDashboardView.vue) | 未检出中文，待验收 | 0 | 0 |
| [TeacherRosterView.vue](../web/src/views/TeacherRosterView.vue) | 未检出中文，待验收 | 0 | 0 |
| [TeachingMonitoringView.vue](../web/src/views/TeachingMonitoringView.vue) | 模板未检出，脚本待核对 | 0 | 3 |
| [TeachingPreferencesView.vue](../web/src/views/TeachingPreferencesView.vue) | 未检出中文，待验收 | 0 | 0 |
| [TeachingTasksView.vue](../web/src/views/TeachingTasksView.vue) | 未检出中文，待验收 | 0 | 0 |
| [TimetableView.vue](../web/src/views/TimetableView.vue) | 未检出中文，待验收 | 0 | 0 |
| [TuitionView.vue](../web/src/views/TuitionView.vue) | 未检出中文，待验收 | 0 | 0 |
| [UsersView.vue](../web/src/views/UsersView.vue) | 未检出中文，待验收 | 0 | 0 |
| [VenueDisplayView.vue](../web/src/views/VenueDisplayView.vue) | 未检出中文，待验收 | 0 | 0 |
| [VenueDisplaysView.vue](../web/src/views/VenueDisplaysView.vue) | 未检出中文，待验收 | 0 | 0 |
| [WarningsView.vue](../web/src/views/WarningsView.vue) | 模板未检出，脚本待核对 | 0 | 4 |
