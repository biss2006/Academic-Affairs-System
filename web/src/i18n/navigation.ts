import { currentLocale } from './index'

const englishLabels: Record<string, string> = {
  '毕业论文／设计': 'Graduation thesis / project',
  '业务设置': 'Business settings',
  '教务总览': 'Academic overview', '学期校历与日程': 'Academic calendar', '统计报表': 'Reports',
  '我的实验': 'My experiments', '实验管理': 'Experiment management', '实验安排': 'Experiment schedule', '项目与场次': 'Projects and sessions', '实验成绩': 'Experiment grades',
  '组织与权限': 'Organization and access', '组织机构': 'Organization', '学年学期': 'Academic terms', '教学场所': 'Teaching facilities', '教师档案': 'Teacher records', '学生档案': 'Student records', '用户与权限': 'Users and access', '插件中心': 'Plugins', '运维与审计': 'Operations and audit', '导入与数据质量': 'Imports and data quality',
  '教学建设': 'Curriculum development', '课程分类': 'Course categories', '课程库': 'Course catalog', '授课科目申报': 'Teaching qualification requests', '授课资格审核': 'Teaching qualification review', '培养方案': 'Curriculum plans', '等价课程规则': 'Course equivalency rules', '我的培养方案': 'My curriculum plan', '教学任务': 'Teaching tasks',
  '教学运行': 'Teaching operations', '排课与课表': 'Scheduling and timetables', '我的课表': 'My timetable', '我的授课课表': 'My teaching timetable', '空闲教室': 'Available classrooms', '场地信息展牌': 'Venue displays', '班级课表查询': 'Class timetable', '课表查询中心': 'Timetable search', '教室借用': 'Classroom reservations', '教室借用审核': 'Reservation review',
  '校园报名与缴费': 'Campus registration and payment', '校园支付与报名': 'Campus payments and registration', '学生余额管理': 'Student balances', '我的学费': 'My tuition', '学费管理': 'Tuition management', '教室报修与维修': 'Classroom repairs', '学生选课': 'Course selection', '选课管理': 'Course selection management', '修读课程管理': 'Course enrollments',
  '住宿服务': 'Housing services', '宿舍管理': 'Dormitory management', '我的住宿服务': 'My housing services', '宿舍数据总览': 'Dormitory overview', '楼栋与床位管理': 'Buildings and beds', '宿舍分配与调宿': 'Room allocation and transfers', '住宿申请审批': 'Housing applications', '宿舍卫生成绩': 'Dormitory hygiene scores',
  '教学考核': 'Teaching assessment', '教学监测': 'Teaching monitoring', '教学点名': 'Attendance check-in', '我的考勤': 'My attendance', '学生评教': 'Course evaluation', '评教结果': 'Evaluation results', '教学评价': 'Teaching evaluation', '选课名单': 'Class roster', '本学期成绩': 'Current grades', '成绩录入': 'Grade entry', '成绩管理': 'Grade management', '学业成绩总览': 'Academic performance', '教学班成绩分析': 'Class grade analytics', '成绩分析中心': 'Grade analytics', '运行数据分析': 'Operational analytics',
  '考试管理': 'Examinations', '其他考试成绩': 'Other exam results', '我的考试': 'My exams', '我的监考': 'My invigilation', '我的补考': 'My makeup exams', '补考监考': 'Makeup exam invigilation', '补考安排': 'Makeup exam schedule',
  '体育健康': 'Physical education and health', '我的体测': 'My fitness tests', '体测管理': 'Fitness test management', '学生发展': 'Student development', '我的综合测评': 'My comprehensive assessment', '综合测评': 'Comprehensive assessment',
  '学籍与服务': 'Student records and services', '个人信息': 'Profile', '学籍异动': 'Status changes', '异动审核': 'Status change review', '电子成绩单与证明': 'Transcripts and certificates', '官方凭证签发': 'Official document issuance', '审批工作台': 'Approvals', '学业预警': 'Academic warnings',
  '毕业管理': 'Graduation', '学业规划与毕业模拟': 'Academic planning and graduation simulation', '毕业资格': 'Graduation eligibility', '毕业审核': 'Graduation audit', '学位结果': 'Degree result', '学位授予': 'Degree awards', '毕业离校': 'Graduation clearance', '离校办理': 'Clearance processing',
  '工作台': 'Workspace', '课程与培养': 'Courses and curriculum', '教学管理': 'Teaching', '考试与成绩': 'Exams and grades', '学生事务': 'Student affairs', '校园服务': 'Campus services', '系统管理': 'System', '常用': 'Favorites', '常用功能': 'Favorite features', '处分管理': 'Discipline management',
  '系统全域管理': 'System-wide administration', '校级教务管理': 'University academic administration', '学院教务管理': 'College academic administration', '宿舍管理工作台': 'Dormitory administration', '学生工作管理台': 'Student affairs administration', '辅导员班级工作': 'Counselor workspace', '教师教学工作': 'Teacher workspace', '学生学业服务': 'Student workspace', '教务工作台': 'Academic workspace', '教务管理': 'Academic administration',
}

export function localizeNavigationLabel(label: string) {
  return currentLocale.value === 'en-US' ? englishLabels[label] ?? label : label
}
