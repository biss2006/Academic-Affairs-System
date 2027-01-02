# 明序校园综合服务平台

<p align="center">面向普通高校教学管理、学业服务与校园生活的一体化综合服务平台。</p>

<p align="center">
  <img alt="ASP.NET Core 11" src="https://img.shields.io/badge/ASP.NET%20Core-11-512BD4?logo=dotnet&logoColor=white">
  <img alt="Vue 3" src="https://img.shields.io/badge/Vue-3-4FC08D?logo=vuedotjs&logoColor=white">
  <img alt="TypeScript" src="https://img.shields.io/badge/TypeScript-7-3178C6?logo=typescript&logoColor=white">
  <img alt="MySQL 8.4" src="https://img.shields.io/badge/MySQL-8.4-4479A1?logo=mysql&logoColor=white">
  <img alt="Docker" src="https://img.shields.io/badge/Docker-ready-2496ED?logo=docker&logoColor=white">
  <img alt="产品版本 v4.1.0" src="https://img.shields.io/badge/version-4.1.0-F59E0B">
  <a href="LICENSE"><img alt="License: GPL v3" src="https://img.shields.io/badge/License-GPL%20v3-blue.svg"></a>
</p>

> 系统前端采用 Vue 3，生产入口为 `web`。

## 快速导航

| 想做什么 | 从这里开始 |
| --- | --- |
| 在本机开发 | [热更新模式](#本地开发热更新模式) |
| 快速体验单服务应用 | [单服务模式](#本地开发单服务模式) |
| 部署到生产环境 | [MySQL 8.4 生产部署](#mysql-84-生产部署) |
| 使用 Docker / Compose | [跨平台发布与 Docker](#跨平台发布与-docker) |
| 构建 Android App 或 OTA 包 | [Capacitor Android App](#capacitor-android-app) |
| 编写受信任 SDK 插件 | [插件 SDK 文档](https://git.biss.click/biss/Academic-Affairs-System/wiki/plugin-sdk) |
| 查阅角色与业务操作手册 | [项目 Wiki](https://git.biss.click/biss/Academic-Affairs-System/wiki) |

审批中心汇总业务待办，支持按通知定位、查看审核进度和按权限查询审批审计。超级管理员可按事项设置申请时间，并启用参照校历节假日和调休计算的办理时限提示。学生可在“个人信息”直接保存联系方式等资料，身份类字段由校级或所属学院的授权管理员审核后生效。部分审批的最终操作仍在对应业务页面完成。

免修、缓考按开课学院限定审核范围，课程替代按学生所在学院限定。审批沿用申请时保存的审核角色。每次审核在同一事务内保存决定、审核记录、相关成绩变更及已关联账号的学生通知。重复处理返回冲突。整张成绩单或该学生的成绩已经发布时，免修和缓考不能直接获批，申请保持待审，成绩调整需走成绩更正流程。课程替代通过后由培养方案和毕业审核读取，不改写成绩。

这三类申请在写入时复核申请时间窗、课程资格和重复申请。申请、附件记录和审核人通知一并提交。通知按申请时的审核角色及账号的有效数据范围发送，同一账号只收一条。附件在事务外上传，提交失败且确认未提交时清理本次上传的文件。若提交结果无法确认，系统保留文件并记录存储键，供管理员核对。

## v4.1.0 更新与升级

| 使用者 | 本次变化 |
| --- | --- |
| 学生 | [从毕业模拟导入选课试排](#从毕业模拟到选课试排)，核对跨批次冲突，在同一批次内换课，失败保留原名额。 |
| 校院教务 | 在非草稿选课批次查看候补需求和扩容建议，导出当前权限范围内的数据。通过[教学运行异常检测](#教学运行异常检测)跟进排课、容量、成绩等问题。 |
| 申请人和审核人 | [审批时限与催办](#审批时限与催办)增加临期提示、超时筛选、课程申请站内催办及办结统计。 |
| 校级管理人员 | 使用[学期初始化](#学期初始化)核对教学准备情况，按需复制另一学期的节次。 |

从 v4.0.0 升级时，备份数据库并停止旧实例，用新版本执行 `--migrate-only`，确认 MySQL 已应用 `20270102041515_TeachingIssueNotes` 后再启动服务。升级后检查 `/health/live`、学期初始化及教学异常记录读写。回退应用时保留新增表和已写入的处理记录。

本版还合并了工作台、收件箱、选课名单和候补排名的部分统计查询。前端路由按业务拆分，后端控制器写入统一由模块命令处理，详见[模块边界检查](#模块边界检查)。

## 项目概览

新建学位审核批次默认要求同一毕业届次的论文最终通过且成绩已发布，也可选择进一步要求定稿已归档锁定，或明确选择不检查论文以兼容原规则。已有批次保持原规则。论文缺失、未发布或未通过会影响自动授予建议，仍沿用原有人工复核流程。计算保存论文来源、状态、已发布成绩和发布时间快照；草稿批次在论文结果变化后需重新计算，已发布学位结果不自动改变。管理员与学生页面、导出使用同一快照，不展示未发布的论文成绩。

访问根地址可查看公开门户、公告和公开服务入口；登录后可进入原有工作台。超级管理员和教务管理员可在“门户公告管理”创建、编辑、置顶、发布或撤回公开公告，并设置有效时间。仅已发布且在有效期内的公告可匿名查看；个人通知仍在登录后的通知中心。公告支持富文本排版、表格和通过网址插入图片；不支持上传附件或图片。升级时须按现有 `--migrate-only` 流程应用 MySQL 迁移，SQLite 开发库由开发迁移创建公告表。


毕业论文支持课题申报与师生双选、任务书确认、中期检查、评阅、答辩和归档。新建批次时，可启用答辩资格审核、加权成绩与导师定稿确认；管理员必须填写导师、评阅、答辩三项权重，总和为 100%，保存后固定。导师和评阅教师分别录入分项成绩，学院确认当前送审稿的答辩资格后安排答辩；答辩组长录入答辩环节成绩，系统按该轮保存的成绩和权重计算总评（保留两位小数）。学生在结果发布前不能查看总评成绩。

启用上述规则后，定稿须先经导师确认，再由学院核对归档材料清单并锁定。启用过程管理的批次还需具备已确认任务书和已通过中期检查；指导记录列入清单但不强制要求。归档导出包括结果台账、附件材料清单和过程记录，台账保留分项成绩与权重。已有批次保留原有评分和归档方式。升级时须先按下文的 `--migrate-only` 流程应用新增 MySQL 迁移；SQLite 开发库由开发迁移补齐字段。

课题审核、双选申请、任务书确认、中期检查及延期／变更审批会向相关师生或有权限的管理员发送业务通知；通知与业务更新一并保存，重复或失效操作不重复发送。通知可直接打开对应批次的双选窗口或学生论文的过程管理窗口，链接访问仍由服务端核验当前身份和数据范围。

未强制过程管理的批次也可自愿提交中期检查；是否具备检查记录与是否强制检查分别判断。本人创建、尚待确认或审批的任务书及过程申请可撤回，已批准、已退回或属于历史题目／导师的记录不能撤回。撤回保留原有内容和审核意见，并通知相关办理人；如仍需办理，可重新提交。

| 层级 | 技术与职责 |
| --- | --- |
| 服务端 | ASP.NET Core 11、EF Core 11、ASP.NET Core Identity；承担认证、授权、数据范围和业务约束 |
| Web | Vue 3、TypeScript、Vite、Element Plus；提供管理端与师生服务界面 |
| 移动端 | PWA 与 Capacitor Android；支持扫码、定位签到及可回滚的前端 OTA |
| 数据与基础设施 | 开发环境 SQLite；生产环境 MySQL 8.4，可选 Redis、RabbitMQ 与 ClickHouse |
| 发布 | systemd、Docker Compose，以及 `linux/amd64` / `linux/arm64` 容器镜像 |

## 核心能力

超级管理员可在“业务设置”维护学校名称、平台全称、简称、定位语和介绍。Web 和 PWA 可从服务端读取运行时品牌，`src/Jiaowu.Api/appsettings.json` 的 `Branding` 节提供默认值，也用于构建期品牌配置。更改 Capacitor 原生应用的展示名称需要重新构建原生包。

| 领域 | 已覆盖能力 |
| --- | --- |
| 教学运行 | 基础数据、师生档案、课程库、培养方案、教学任务、排课课表、选课、成绩、考试与考场 |
| 学业全周期 | 学籍异动、毕业审核、学位授予、离校办理、电子凭证与公开验真 |
| 审批与通知 | 待办与审核进度、按事项设置申请时间、审批附件及审计、站内通知及可选邮件和 Web Push |
| 数据导出 | 已接入的管理列表支持自定义字段及顺序，导出为 Excel、TXT 或 DBF；教学班另有详细 Excel 和 Moodle CSV |
| 体育与校园生活 | 国家体质健康测试、宿舍楼栋/床位、入住分配、调退宿审批、宿舍卫生检查与发布 |
| 移动与提醒 | PWA 安装、Android 原生扫码/定位签到、iCalendar 订阅、App OTA 更新、桌面组件与快捷入口 |
| 平台治理 | 角色与数据范围、个性化常用导航、操作审计、归档、缓存、后台任务、监控、插件与单点登录 |

### 学期初始化

超级管理员和教务管理员可在学期管理页打开“学期初始化”，选择已启用且未归档的学期，或先新增学期。向导按实际数据核对校历、节次、培养方案、教学任务、排课和选课批次。专业年级与教室统计为全校范围。周数按起止日期每七天一周计算，调休记录数不代表节假日已全部同步。

目标学期没有节次时，可选择来源学期，预览并确认复制全部节次（含停用项）。来源变化或目标已有节次时请刷新重查。向导不会复制名单、成绩或审批记录。任务生成、排课冲突检查、发布和开放选课分别在各业务页操作。浏览器后退可回到原学期重新核对，未提交的表单不会由向导保存。

### 从毕业模拟到选课试排

启用毕业相关插件后，学生在毕业模拟中安排课程，点击对应学期的“导入选课试排”。系统按行政班年级、学期起始年份和春秋季匹配实际学期，不将暑期批次套入春秋学期。仅在匹配的开放批次中加载草稿。返回毕业模拟可恢复当前网页会话内的安排，刷新网页或切换账号后不保留。

也可在学生选课页开启“培养方案选课助手”，查看当前批次对应学期的必修缺口、重修和下学期建议。单一匹配教学班自动试排，多班可切换。时间冲突检查包含本人同学期其他批次已选课程，门数和学分按当前批次计算。替代课程候选依据专业和年级适用规则展示，须通过课程并获批后才认定。试排不锁定名额，不自动提交，正式选课由原接口逐门校验。

### 教学运行异常检测

在教学监测页选择学期，打开“教学运行异常检测”。列表使用当前学院和关键词，按教学班与异常类型分别计数。已发布任务检查缺少教师、排时课程缺少已发布课表、已排教室容量低于任务容量。成绩沿用教学监测的退回、逾期与结课未发布规则。在班人数是教学名单人数，不代表每项异常实际受影响的人数。

校院教务还可查看开放批次中的候补和普通选课超额，以及当前学期非在读学生仍有正式选课记录的教学班。考试插件开启时，校级教务可检查已发布考试的考场缺失、超容与监考人数不足。校院教务可以追加处理说明，重新检测后不再命中的异常移出列表，历史记录仍按权限可查。处理记录关联的教学任务受外键保护，不能直接删除。

升级 MySQL 时按现有迁移流程先应用 `20270102041515_TeachingIssueNotes`。该迁移新建处理记录表，回退应用时保留该表，执行降级迁移前须备份处理记录。

### 审批时限与催办

启用业务设置中的审批时限后，审批中心在待办到期前一小时显示临期提示，可按工作日处理目标筛选超时待办，同时设置等待小时数时须满足两个条件。申请人可在免修、缓考、课程替代的审批进度中查看期限，超时后向符合原审核角色和当前数据范围的审核人发送站内催办。每次成功后保留站内回执，按最近回执限制 24 小时内重复发送。催办不触发邮件或浏览器推送。

管理人员可在待办页查看权限范围内最近 100 件已通过或驳回的上述课程申请，按当前校历重新计算按时办结率，平均耗时为提交至审核的自然小时。缺少同步节假日的年份按周末规则计算，统计仅供参考。

### 教学与学业服务

当前已实现系统登录与角色权限、基础数据、用户管理、教师档案、学生档案、课程库、培养方案、教学任务、排课课表、学生选课、成绩管理、考试考场、学籍异动、毕业审核、学位授予、毕业离校和首页统计。人员及课程列表支持组合筛选、服务端分页和完整增删改查；培养方案支持课程模块、专业年级版本、复制新版本、发布与旧版本归档，已发布版本可继续维护名称、学分说明和课程结构，适用专业、入学年级及版本号保持锁定；教学任务支持学期课程开设、多教师、合班、容量校验、发布与结课，公共课由校级教务负责、专业必修/专业选修/实践课下放课程所属学院管理，并支持教师按学期申报授课科目、学院审核授课资格、公共课按若干行政班合并教学班，以及在审核通过的教师池中随机均衡分配后批量生成草稿；排课支持学期作息维护、单双周与周次节次、课程可用时间、校区/教学楼/指定教室约束、不占用教室课程、教室容量、教师/行政班/教室冲突校验、自动生成、手工微调和版本化发布；教师和学生可启用个人教学日历订阅，将固定课程、考试/监考、补考及灵活课程提醒同步到支持 iCalendar 的客户端，并可重置或停用订阅地址；选课支持批次时间窗、投放范围、容量与学分上限、重复课程与课表冲突校验、退课截止时间、满员候补、顺位查询、同批次换班或换课（须允许退课且目标班有余位、无候补，校验失败保留原名额，成功后可在选课通知查看记录）、退课后资格复核与自动递补，以及正式名单和候补队列管理。校院管理人员可在非草稿批次打开“选课需求分析”，按权限查看教学班候补排名、筛选有候补的班级并导出 Excel。需求按当前已选和候补人次合计，满足率为已选人次占比，不含未登记意愿或已退出记录。建议增额受教学任务和已发布课表最小教室容量限制，仅供人工复核，不改变投放配置；成绩管理支持分项比例、批量录入、特殊考试状态、自动总评与绩点、教师提交、学院审核、校级发布和学生成绩单；考试管理支持考试计划、场次、考场容量、监考教师、考生名单以及考场/监考/学生时间冲突校验；学籍异动支持休学、复学、退学申请，辅导员、学院、学校三级顺序审核，学生撤回，以及最终审批后自动同步学籍状态；学籍状态中断会同步限制后续选课、考勤、考试和课程名单等教学流程。实验课程已预约记录会保留异动影响审计，获批异动后仍可跟进取消尚未开始的实验预约；毕业审核按入学年级匹配已发布培养方案，以正式成绩计算总学分、必修通过和未解决不及格课程，支持学院范围查看、人工复核、校级锁定发布和学生结果查询；学位授予可用毕业审核草稿试算，发布时逐人核对已发布毕业资格，按正式成绩加权平均绩点生成规则结论，支持学院人工复核、校级发布锁定和学生结果查询；毕业离校支持自定义事项与责任部门，按校级、学院、辅导员角色分工办理，强制数据范围校验，学生进度查询，以及必办事项全部完成后的批次锁定。

课程库支持下载标准模板后批量导入 `.xlsx`，按课程编码新增或更新，并在整批校验失败时不写入任何课程；课程可选择百分制、通过/不通过或 A—E 等级制，服务端统一计算通过状态与绩点，其中通过/不通过制不计入 GPA、等级制按 A=4 至 E=0 计入 GPA；课程组成员分别维护建议学期，导入培养方案时直接采用每门成员课程的配置。授课资格既支持教师申报后审核，也支持学院在本院教师范围内直接分配；学生可在“我的培养方案”中查看本人适用的已发布方案，并按已完成、在读、重修中、未通过、待完成和未修读状态核对课程与学分进度。

体测模块按批次录入或导入身高、体重、肺活量、速度、柔韧、力量和耐力项目，服务端依据学生性别与标准快照计算单项、加分、总分和等级，并支持缺测、缓测、免测等特殊状态、关注筛选、学院/行政班数据范围及发布后学生查询。宿舍综合服务覆盖楼栋、房间、床位与入住关系的 Excel 合并导入导出、服务端分页的未分配学生查询、人工分配、同专业优先的后台自动分配预览、调宿/退宿两级审批和住宿历史；卫生检查按五个 20 分项目自动汇总，可合并导入、发布和按学生实际入住时间展示历史结果，已发布批次后续更正不会退回草稿。

登录后的主导航支持按当前账号收藏、排序最多 12 个常用功能，并可恢复当前角色的默认配置；配置保存在服务端，可在桌面端和移动端沿用。菜单可见性仍只用于交互，不能替代后端角色、数据范围和插件状态校验。

### 安全、权限与扩展

权限采用后端强制校验的角色与数据范围模型。多角色账号按 `All > College > Class > Self` 取最高数据范围：校级角色可访问全校数据，院系管理员限定本学院，辅导员通过稳定的账号 ID 绑定所带行政班，教师和学生限定本人及当前教学关系；前端菜单和路由限制仅作为交互辅助，不替代 API 授权。

系统提供统一插件平台。`SuperAdmin` 可以从“组织与权限 → 插件中心”启用或停用内置业务插件；状态变更同时作用于菜单、前端路由和对应后端 API，停用不会删除插件已有数据。插件只控制业务能力是否开放，原接口的角色与数据范围校验仍然有效。生产环境升级后需先执行数据库迁移，再启动新版本服务。

插件平台同时支持经过受信任发布者 RSA-PSS/SHA-256 签名的 SDK 插件包。包上传后只进入暂存区，管理员标记激活或回滚后必须重启服务；启动时系统会再次校验签名、Host API、清单和包哈希，然后装载程序集并按事务执行插件迁移。SDK、示例插件、发布者公钥配置和打包流程见 [插件 SDK 文档](https://git.biss.click/biss/Academic-Affairs-System/wiki/plugin-sdk)。不受信任的第三方代码仍不得作为进程内插件安装。

访问令牌绑定到服务端登录会话，服务端在每次认证时校验会话状态。退出会立即撤销该会话，刷新令牌轮换后旧访问令牌也失效；其他设备的独立会话不受影响。升级时，不含会话标识的旧访问令牌会被拒绝，仍有效的刷新令牌可换取新令牌；无法刷新时需要重新登录。

人员档案与登录账号分开维护。新增或 Excel 导入学生、教师档案时不会自动创建账号，也不会在修改档案时同步账号。学生首次使用前，教务或学院管理员在人员档案中为权限范围内尚未激活的在籍学生签发激活凭据，并通过可信渠道单独交付本人。学生在登录页“自助激活”填写档案信息、激活凭据及新密码后，系统才创建 Identity 登录账号并关联学生角色。凭据有效期 24 小时，与学生及档案版本绑定；档案修改或账号激活后失效。重复签发不会撤销仍在有效期内的先前凭据，发生泄露时应先变更学生档案以使先前凭据失效后再签发。多实例部署需持久化并共享 ASP.NET Core Data Protection 密钥，确保凭据在实例间和重启后可验证。`AspNetUsers` 作为 ASP.NET Core Identity 的内部安全存储，负责密码哈希、登录锁定、角色和令牌。

官方电子凭证支持学生自助申请和教务代签，由服务端生成成绩单与学籍状态证明 PDF，并提供唯一凭证编号、二维码公开验真、下载记录、失效和重签；生产部署应通过 `OfficialDocuments__PublicBaseUrl` 配置二维码使用的最终 HTTPS 根地址。

## 项目结构

```text
├─ src/                 ASP.NET Core API、领域服务与插件抽象
├─ tests/               后端自动化测试
├─ web/                 当前生产前端（Vue 3）
├─ packages/CaptchaKit/ CAPTCHA 子模块
├─ Academic-Affairs-System.wiki/ 独立 Wiki 子模块（使用、部署与开发手册）
├─ deploy/              systemd 等部署资源
└─ .gitea/workflows/    发布、打包及多架构镜像工作流
```

### 后端启动与持久化

`src/Jiaowu.Api/Program.cs` 编排配置校验、服务注册和运行模式。数据库与缓存、身份认证与授权、业务服务、HTTP 策略、中间件管道和健康检查分别在同目录的 `Program.*.cs` 中维护。Worker 分支独立启动，数据库初始化仍由 API 负责。

`Infrastructure/Persistence` 下的 `AppDbContext.cs` 按顺序调用各业务域的模型配置。`DevelopmentSqliteMigrator.cs` 编排旧 SQLite 库的升级步骤，SQL 定义按业务域放在 `DevelopmentSqliteMigrator.*Statements.cs`。追加升级时检查前置表和列，保留已发布的迁移标识与执行顺序。`DemoDataSeeder.cs` 集中管理空库检查和事务，具体写入与数据定义见同名分文件。

### 模块边界检查

- `dotnet test Jiaowu.slnx -c Release --filter FullyQualifiedName~ModuleArchitectureTests` 检查模块命名空间、分层、跨模块契约和循环依赖。基础设施不得引用控制器，控制器和查询层不得直接写库。新增业务写入放到所属模块的命令中。
- `pnpm --dir web modules:check` 检查前端模块边界和本地导入环，类型导入不计入运行时依赖。前端构建会执行这项检查。达到 500 行的业务源码会触发维护提示，语言资源、类型声明和数据库迁移不计入。独立构建前端时，只有同一工作区包含主 API 源码才会一起检查 C# 文件行数。
- 上述静态检查覆盖显式引用和常见写入调用。通过依赖注入、间接调用和动态解析访问的业务仍需结合权限、数据范围和事务测试验证。

### 前端业务模块

路由从 `web/src/modules/<业务名>/views` 按需加载页面。构建检查禁止在 `web/src/views` 放置源码或从该目录加载页面。业务组件、组合式函数、请求和类型就近维护，跨模块请求仍复用 `web/src/api`，翻译通过原有语言入口加载。

大型页面由父组件创建页面状态，在模块内的 `composables` 中维护请求、表单和生命周期。独立弹窗、筛选区等放在同模块的 `components` 中，通过 props 接收所需状态，避免重复初始化请求。拆出模板时，将对应的 scoped 样式和窄屏规则一起移到子组件。

- `grades` 管理课程成绩、教学班分析、课程成绩统计与学生学业概览。教学班和课程共用分析列表，课程明细表、教学班图表、定时刷新设置和课程讨论分别维护。教学班图表在离开分析模式时销毁，历史对比指标保留在页面内。成绩分析的评论草稿和匿名选项按课程隔离，仅在当前页面保留。教学任务筛选、归档操作与任务列表按组件维护，录入表格和统计共用总评预览计算，批次审核和登记册操作分别维护，当前页均分与整册通过率分别展示。学生成绩单、建册权重表单和导入导出分别维护，登记册统一处理自动保存和离页检查，整册与分批审核发布共用保存入口。
- `experiments` 管理实验教学和实验成绩。列表按学期、课程和班级分组，切换查询会取消旧请求。项目编辑中的教学班选择、批量命名、时间和内容分别维护，新建和重置共用表单初值。实验成绩单的评分项和权重校验由独立弹窗管理。录入表与本页统计共用总评计算，提交审核前先保存本页改动，保存失败时保留输入。成绩单组合函数管理请求取消、快照和停止编辑一分钟后的自动保存，导入只刷新发起操作的成绩单。项目编辑、单场与批量排场、场次名单、教师代预约和学生预约由独立组件负责，项目发布、关闭和删除集中处理，发布状态轮询在离开页面时停止。
- `comprehensive-assessments` 管理综合测评。方案列表负责草稿操作和发布，编辑弹窗管理维度、加分规则及保存校验。批次、学生材料申报、申报审核、学生实时预估与正式成绩、结果复核和申诉分别维护。新建批次和调整节点共用时间顺序校验，导出使用当前列表已应用的筛选条件，覆盖全部匹配记录。
- `course-selection` 管理选课轮次、学生选课、教师授课名单及修读课程名单，名单、候补与代选由名单抽屉维护，学生筛选、课表试排和选退课操作集中在学生组件，课表冲突判断独立复用。
- `scheduling` 管理调停课申请与审核、排课版本及公开、班级、个人和教师课表，版本编辑与复制、自动排课任务轮询、单项与批量约束、个人日历订阅分别维护。课表按当前视图统一计算重叠课程的位置。批量导出按学期和资源类型隔离选择，每次最多 100 项。排课作息与优化策略仅在当前学期设置加载成功后可编辑。发布任务按排课版本恢复进度，离开页面停止轮询。
- `examinations` 管理考试、补考和其他考试。考试与补考共用计划弹窗、场次编辑、监考安排和场地筛选，各自按计划数据排除已安排的教学班，其他考试单独展示学生最佳成绩与历史记录。
- `theses` 管理毕业论文选题、开题、过程、答辩和归档。题目分配与工作流共用导师选择器，归档入口仍受服务端权限控制。
- `graduation` 管理毕业资格审核、学位授予和毕业离校。毕业资格与学位审核共用结果筛选、复核校验和保存逻辑，分别使用页码和游标分页，保留各自的结论与发布流程。
- `personnel` 管理师生名册，查询和导出共用筛选参数，教师账号激活由独立弹窗处理。
- `students` 管理个人资料、学籍异动、处分与学业预警。预警跟进任务和处置记录由独立弹窗维护。身份变更面板仍由个人资料和审批中心共用。
- `teaching` 管理教学进度监控与截止时间设置、教师授课申报、资格审核与直接分配、课程目录、等价课程规则、培养方案、课程组、学生方案、学业规划和教学任务。课程、培养方案、教学任务与调停课共用游标分页，手工建班与公共课合班使用独立表单，分别维护授课教师查询状态，共用班级选择器、课程筛选与学时计算。模拟请求会在课程安排变化后失效。
- `approvals` 管理待办、已审记录、申请、进度、设置、请假和审计。查询、提交和审批类型映射在模块内维护。
- `attendance` 管理教师考勤与学生签到、申诉，统一处理服务端时间、倒计时和计时器释放。教师课程统计面板按任务加载并释放图表，动态签到码弹窗在关闭或更换考勤表时停止刷新。
- `evaluations` 管理教学评价方案、学生评分、教师结果和改进跟踪，学生任务与评分表单由独立组件维护。
- `notifications` 管理收件箱、发件记录、收件人选择、富文本编辑和投递设置。三类列表分别维护分页和请求状态。首次撰写时加载收件人范围，切换标签时保留正文和跨页选择，确认发送成功后才清空草稿。
- `base-data` 管理组织、学期、教学楼与教室、课程类别。教室字段和场地性质单独维护，分页查询与导出共享筛选条件。
- `classrooms` 管理学生空闲教室查询、教室借用、学院审核、报修与场地展示。设备维护和展示屏定时刷新独立管理。查询条件变更时旧结果失效，个人记录与审核列表独立加载。
- `calendar` 管理校历、日程编辑和法定节假日同步，年份变更后需重新预览。
- `statistics` 管理综合统计和事件分析，图表实例、缩放与销毁随页面生命周期管理。
- `campus-services` 管理校园注册、学费和校园钱包。收费项目与学分费用明细独立维护，仅管理视图请求历史快照。
- `identity` 管理登录、单点登录、账号激活、个人账号和用户管理。
- `portal` 管理公共门户、公告详情和门户配置。
- `dashboard` 管理工作台，按角色加载学生和教师工作台组件。管理端按角色计算快捷操作、待办与教学进度。学生端独立加载各区数据，切换语言时忽略旧请求的结果。
- `administration` 管理业务设置、运维控制台、许可证、数据质量与插件。操作日志与失败任务由独立面板查询，分别保留筛选条件和页码。数据库备份与隔离恢复演练共用操作面板，过期租约回收由队列面板处理。操作后刷新控制台摘要。
- `dormitory` 管理宿舍、入住申请、分配和卫生评分。楼栋、房间和床位编辑共用房源弹窗组件。入住概览独立管理图表，离开概览时释放实例。分配面板负责跨页选择、人工编排、自动预览和确认入住。卫生评分面板按需加载批次，独立处理录入、导入导出与发布。
- `physical-fitness` 管理体测批次、项目成绩和学生体测结果。批次创建和记录编辑分别维护。编辑记录时切换学号会取消旧查询，保存后刷新当前批次和列表。整批统计与发布确认共用特殊状态计数，切换批次时清空旧统计并忽略迟到的响应。
- `official-documents` 管理证明开具和公开验真。

Web 与 Capacitor 构建都会运行 `pnpm --dir web modules:check`。业务模块可以使用自身和公共代码，不能直接导入其他模块。模块和公共代码都不能直接导入页面。仅 `web/src/router/index.ts` 和 `check-modules.mjs` 的 `routeEntries` 中列出的业务路由文件可动态加载模块的 `views/*.vue` 页面，不能附带资源查询参数。模块内的 `api` 和 `types` 不依赖本模块或公共目录的界面组件和运行时组合函数，`types` 对项目源码只做纯类型引用，可引用本模块组合函数的返回类型。动态导入和 `require` 使用字面量路径，`import.meta.glob` 对匹配到的脚本和组件逐个检查，不能批量导入页面。构建前先运行依赖规则测试。共享能力放在现有公共目录，避免反向引用业务模块。

检查范围包括 `web/src` 中 JS、TS 和 Vue 脚本的静态路径引用、字面量动态导入及 Vue 单文件组件的外部 `src`。运行时拼接路径、自动导入和 CSS 内的引用不在检查范围内。规则回归可在仓库根目录运行 `node --test web/scripts/check-modules.test.mjs`。

### 学业预警模块

`src/Jiaowu.Api/Modules/Warnings/` 管理规则、检测、预警记录与导出、学生确认和风险处置。直接引用 API 程序集的 C# 调用方从 `Jiaowu.Api.Modules.Warnings.Contracts` 引用请求与响应类型。

手动检测和定时检测共用按学生分批的统计逻辑，每批最多 500 人。学期不及格和累计不及格按课程记录计数，绩点取算术平均，缺勤统计包含迟到。定时检测按北京时间匹配启用的规则，学生服务插件停用时不执行。定时规则的执行时间、预警、跟进任务和通知在同一事务内提交。学生可查看本人谈话、帮扶和复核记录全文及记录人，管理端限被指派辅导员、教务管理员和超级管理员查看。

### 教学监测模块

`src/Jiaowu.Api/Modules/TeachingMonitoring/` 管理监测概览、趋势、明细导出、成绩截止时间和教师催办。列表和导出共用学院范围、学期、关键词及“仅看需跟进”筛选。导出接口支持可选参数 `attentionOnly`，默认关闭，最多导出 5000 行。催办记录与教师通知在同一事务内保存，通知写入失败不会占用冷却时间。直接引用 API 程序集的 C# 调用方从 `Jiaowu.Api.Modules.TeachingMonitoring.Contracts` 引用设置和催办契约。

### 教学评价模块

`src/Jiaowu.Api/Modules/Evaluations/` 按方案管理、学生评教、结果统计和教学改进组织读写逻辑。控制器保留路由、角色、审批窗口和响应转换。学生查看表单和提交时均核对有效选课，提交的方案须与教学班同学期，每个维度只能评分一次。学院统计限定在授权学院，普通教师只查看本人授课且已关闭的方案结果。教师创建改进计划时须核对授课关系。

### 后端模块化试点

主 API 仍作为一个进程部署，共用现有 `AppDbContext`、认证和数据范围服务。首批代码位于 `src/Jiaowu.Api/Modules/Grades/`。

| 目录 | 已迁移的职责 |
| --- | --- |
| `Contracts` | 成绩录入、提交、审核、实验成绩同步和定级请求，成绩单详情响应 |
| `Domain` | 成绩计算、成绩与绩点更新、分项提交判断 |
| `Application/Commands` | 创建成绩单、调整权重、录入、Excel 导入、实验成绩同步、定级、分项锁定、分批及整单提交、审核、退回和发布 |
| `Application/Queries` | 成绩单列表和详情、学生个人成绩单、学业概览与排名、课程统计、成绩导出和导入模板 |
| `Application/GradeSheetAccess.cs` | 教学任务与成绩单范围、初始化、录入、审核和发布权限 |
| `Application/GradeWorkbook.cs` | 成绩模板列名、考试状态和评价值的中英文转换 |

`GradesController` 保留路由、请求绑定、角色授权、审批时间窗和 HTTP 响应转换。HTTP 字段和路由保持兼容。直接引用 API 程序集的 C# 代码需将成绩控制器的请求类型引用改为 `Jiaowu.Api.Modules.Grades.Contracts`，将 `GradeCalculator` 的引用改为 `Jiaowu.Api.Modules.Grades.Domain`，将 `NotificationService` 的引用改为 `Jiaowu.Api.Infrastructure.Notifications`。

辅导员按班级范围查看成绩时，批次状态筛选和批次数量只计入包含所带学生的批次。跨班批次的学生预览、人数和分批发布人数只统计所带班级。整单和分批提交会先校验全部目标记录，校验失败时保留原成绩和绩点。

分批和整单发布共用事务内的 `GradesPublished` 处理逻辑。分批发布同步更新该批学生的统计，整单发布仍由定时任务合并刷新统计，已分批收到通知的学生不会再次收到通知。
正式考试和补考在计划与任务状态提交成功后返回 `ExamPlanPublished`，触发课表缓存失效。任务重复投递不会重复发布。

教师个人范围内只能查询本人任教教学班的课程统计。学生在成绩发布后可查询对应统计，包括已分批发布的个人成绩。成绩导入模板随界面语言生成，中文和英文模板均可跨语言上传。旧版中文列名继续有效，分项名称按成绩单原文填写。导入时先校验整份文件，有错误时不会写入其中任何一行。

#### 毕业资格审核与学位授予

`src/Jiaowu.Api/Modules/Personnel/` 提供用户与角色维护、师生档案、个人资料、身份变更审核及 Excel 导入导出。HTTP 入口沿用 `/api/users`、`/api/personnel`、`/api/student/profile` 和 `/api/student-identity-changes`。请求和响应类型位于 `Jiaowu.Api.Modules.Personnel.Contracts`，身份字段变更比较位于 `Domain`。账号与人员导入兼容原中文模板。

`src/Jiaowu.Api/Modules/CampusServices/` 负责收费项目、学费名单、学分核算快照、账单和支付。保留 `/api/fee-catalog` 和 `/api/tuition` 入口。校园报名、订单和钱包沿用 /api/campus-registrations 入口，申请和审核由 Approvals 模块处理。报名、学费与收费项目在各自的事务内共用余额条件扣减与流水写入逻辑。学费和余额调整模板支持中英文表头及旧中文模板。

学生处分模块位于 `src/Jiaowu.Api/Modules/StudentDisciplines/`。沿用 `/api/student-disciplines` 入口，列表、详情、导出、附件和状态变更共用数据范围检查。提交仍受审批时间窗约束，修改前的内容保存在事件快照中。

`src/Jiaowu.Api/Modules/Operations/` 负责运维摘要、告警、审计日志、失败任务查询和 Swagger 设置。`/api/operations` 的失败任务列表在数据库合并分页，按完成时间（缺失时用创建时间）、任务类型和 ID 排序。摘要统计最近 7 天，列表默认查询最近 30 天。

`src/Jiaowu.Api/Modules/Sso/` 负责单点登录票据、身份关联、本地密码校验和会话创建。Keycloak 质询与回调、账号绑定及解绑沿用 /api/auth/sso 下的入口，浏览器与原生应用继续使用原有回调地址和票据格式。

`src/Jiaowu.Api/Modules/Timetables/` 提供已发布课表、个人课表、日历订阅、管理端课表和空闲教室查询。个人查询及 Excel、PDF 导出使用相同的师生身份解析，个人课表不进入公开课表缓存。管理端批量导出逐项检查权限。

`src/Jiaowu.Api/Modules/Dashboard/` 提供工作台概览、分角色问候语和待办统计。独立问候语入口沿用轻量查询，完整概览复用已计算的统计与待办。

`src/Jiaowu.Api/Modules/BaseData/` 提供基础数据与课程库的查询、维护和 Excel 批量导入导出。HTTP 入口沿用 `/api/base-data` 和 `/api/courses`，C# 请求与列表类型位于 `Jiaowu.Api.Modules.BaseData.Contracts`。课程列表和导出共用数据范围及筛选，导入预览与正式写入共用校验。模板支持中英文列头，兼容原中文模板。

`src/Jiaowu.Api/Modules/Graduation/` 提供培养方案管理、学生修读进度、学业规划、毕业资格审核、毕业生重修成绩提醒、离校办理和学位授予。HTTP 入口沿用 `/api/curriculum-plans`、`/api/student/curriculum-plan`、`/api/student/academic-planning`、`/api/graduation-audits`、`/api/graduation-clearance` 和 `/api/degree-awards`。直接调用 C# 的代码从 `Jiaowu.Api.Modules.Graduation.Contracts` 引用请求类型，从 `Jiaowu.Api.Modules.Graduation.Domain` 引用学业规划和审核规则。

- 毕业审核按入学年份选定学生，按当前行政班年级匹配培养方案。毕业结果发布时，同一事务内将符合条件的在读学生更新为已毕业。
- 学位试算按毕业届次、入学年份和学生匹配最近计算的毕业审核结果，可引用草稿。正式发布逐人比对最近计算的已发布结果，要求毕业审核结果 ID 和结论均与试算快照一致。任一人不匹配时整批保持草稿，保留复核记录。若来源相同且结论未变，毕业审核发布后可直接发布学位结果。若重算了毕业审核或更改了结论，应先重算学位并重新复核。重算会替换草稿中的人工复核结论。
- 成绩更正终审在审批事务内顺序分发 `GradeCorrected` 事件。成绩模块重建学生统计并按成绩单排队刷新课程统计，毕业模块为同入学年级的空闲草稿排队重算。任务沿用现有 Outbox，任一处理失败整笔回滚，成功提交后再使学生统计缓存失效。
- 管理员提交计算和成绩更正终审触发的重算共用任务队列。执行时复核提交账号及教务权限，结果替换和计算成功状态一起提交。计算排队或运行时禁止复核、发布、删除和重复提交。计算失败后保留上次结果，须重新计算成功再发布。
- 升级前备份数据库，在维护窗口按既有 `--migrate-only` 流程应用 `20261222003702_GraduationCalculationSnapshots`。MySQL 新增五个可空字段。旧队列任务缺少提交人时需由管理员重新提交，旧学位草稿缺少毕业结论快照时需重算并复核。已发布结果保留，历史说明缺少英文版本时按原文显示。SQLite 开发库升级沿用仓库配套运行时。

#### 毕业论文

`src/Jiaowu.Api/Modules/Theses/` 覆盖批次、名单、选题、过程管理、开题、稿件、评阅、答辩、成绩发布和定稿归档。HTTP 入口仍为 `/api/graduation-theses`，C# 调用方从 `Jiaowu.Api.Modules.Theses.Contracts` 引用请求类型。

- `Application/ThesisAccess.cs` 集中管理学院、学生、导师、评阅人及答辩组的数据范围和阶段条件。附件查询核对项目、提交版本与附件归属，控制器负责文件响应。
- `Application/Commands` 保留版本冲突检查、通知与附件保存流程。命令失败后清除跟踪状态，避免后续保存写入未通过校验的变更。上传沿用现有文件暂存和回滚清理机制。
- `Domain/ThesisRules.cs` 负责权重、分数精度、答辩加权计算和状态变更。录分使用答辩轮次保存的权重快照。
- `Application/Queries` 提供列表、详情、任务、材料和归档台账查询。成绩未发布时仍按角色限制可见字段。

#### 正式考试计划与场次

`src/Jiaowu.Api/Modules/Examinations/` 负责正式考试计划列表和详情、计划创建与删除、场次单条和批量操作，以及可用教室、监考教师和学期节次查询。计划和场次写入共用 `CommandTransaction`，提交后清理课表缓存。非管理角色只能查看已发布计划。控制器保留 HTTP 路由和角色授权。

正式考试和补考的编排服务位于 `Examinations.Application.Commands`，监考候选与审批排除查询位于 `Application.Queries`，时间冲突规则位于 `Domain`。后台任务调度与签到表工作簿生成仍由基础设施负责。

其他考试沿用 `/api/other-exams`。直接调用 C# 的代码从 `Jiaowu.Api.Modules.Examinations.Contracts` 引用批次和成绩请求。手工保存与 Excel 导入只合并提交的学生，保留其他成绩和已有参加次数。导入支持中英文模板，在事务外解析文件，写入时重新核对评价方式、满分和等级配置。

直接引用 API 程序集的 C# 调用方请从 `Jiaowu.Api.Modules.Examinations.Contracts` 引用 `ExamPlanRequest`、`CreateExamSessionRequest`、`CreateExamSessionsBatchRequest` 和 `RemoveExamSessionsBatchRequest`。自动编排请求 `ExamAutoArrangeRequest` 也在该命名空间。正式考试和补考共用编排、发布的入队命令与任务查询，按考试类型隔离。任务与 Outbox 消息同事务写入，同一计划有发布任务时不能再提交编排。

正式考试和补考的编排、发布执行器在事务内检查提交账号、锁定状态、超级管理员或教务管理员角色及计划状态。缺少提交人或权限已失效的旧任务会失败，需要管理员重新提交。业务写入与任务成功状态一起提交。系统异常由后台队列按现有上限重试，提交后清理课表缓存失败只记警告。新任务的结果和错误支持中英文切换，历史纯文本按原文显示。

补考计划、归档和场次维护共用考试模块的写入事务。补考请求 `MakeupExamPlanRequest`、`CreateMakeupExamSessionRequest`、`CreateMakeupExamSessionsBatchRequest` 位于 `Jiaowu.Api.Modules.Examinations.Contracts`。已发布计划详情中的登记名单和成绩仅向管理员及该教学班任课教师返回，原成绩和缓考申请关联标识仅管理员可见。已有登记的场次不能直接更换教学班。

学生登记和成绩请求 `EnrollStudentsRequest`、`RecordMakeupScoreRequest` 同属考试模块的 `Contracts`。`MakeupExamEligibilityService` 位于 `Jiaowu.Api.Modules.Examinations.Application.Queries`，手工登记和自动生成沿用同一资格查询。补考录分整批核对任课关系、登记和原课程成绩归属。历史登记缺少原成绩标识时，仅关联同一教学班、同一学生的成绩。原始分数保留在登记中，成绩模块按原权重计算缓考总评，补考合格按 60 分记。成绩备注按录分时的请求语言保存，历史备注保持原文。

补考自动生成按每批最多 100 个教学班查询资格，优先处理已批准的缓考。已有场次的教学班会跳过，新场次使用两个连续节次，避开本计划已占用的时段。生成结果、登记和任务完成状态在同一事务提交，执行期间显示运行状态，提交后显示最终计数。升级前备份数据库，按现有 `--migrate-only` 流程应用 `MakeupExamAutoRequester`。迁移为旧任务保留空提交人，旧待执行任务需要管理员重新提交。回退迁移会丢失新增的提交人信息。

正式考试名单与个人考试安排由 `ExamStudentQueries` 查询。`ExamSignInExportRequest` 和 `ExamScheduleResponse` 位于 `Jiaowu.Api.Modules.Examinations.Contracts`。直接导出和后台导出共用 `SignInQueries`，按最新学籍、免修、缓考和考试资格过滤。后台生成前和保存文件前均检查提交人的管理权限。工作簿与文件名采用提交时的语言，未记录语言的旧任务使用中文。计划删除后无法查询或下载其签到表任务。

#### 排课方案与任务

`src/Jiaowu.Api/Modules/Scheduling/` 负责排课方案、手工课表条目、预检、自动排课与发布任务的提交和查询。直接引用 API 程序集的 C# 调用方请从 `Jiaowu.Api.Modules.Scheduling.Contracts` 引用请求和任务响应。排课设置的优化参数、时间段和教学任务约束共用排课写入事务，时间段替换提交后再清理课表缓存。遗传算法、偏好评分和资源冲突判断位于模块的 `Domain`。自动排课和发布执行器位于 `Application.Commands`，仍由原后台任务队列调度。

调停课、教学任务和教室预约的查询位于 `Scheduling/Application/Queries`。调停课读写共用授课范围和周次换算，教室预约的可用性查询、创建和审批共用时段校验。直接引用教室预约响应类型的 C# 调用方需从 `Jiaowu.Api.Modules.Scheduling.Contracts` 引用 `ClassroomReservationDto` 和 `ClassroomReservationTimeSlotDto`。Moodle 批量关联预览和写入限定在同一学期、课程及已发布的教学任务内，只补充尚未关联的任务。

这三类业务的写入逻辑位于 `Scheduling/Application/Commands`。调停课审批和教室预约审核通过 `Approvals/Contracts/ISchedulingReviewWriter` 记录决定，业务状态、审核记录和站内通知随事务提交。教学任务的单条与批量发布共用发布校验。直接引用 API 程序集的 C# 调用方需从 `Jiaowu.Api.Modules.Scheduling.Contracts` 引用对应请求类型和 `TeachingTaskBatchOperation`，HTTP 路径和字段保持不变。

任务开始和最终写入时都检查提交账号是否启用、未锁定且仍有超级管理员或教务管理员角色。缺失提交人的旧待执行任务会失败，需要管理员重新提交。遗传搜索在事务外运行，新增课表条目和任务成功状态一起提交。发布先报告预检进度，在写入事务中重新检查课表和教学任务，再归档旧版本、重建正式课表并完成任务。缓存清理失败只记录警告，不撤销已提交的发布。

预检返回未排教学任务总数，另按教学任务编号和 ID 返回最多 20 条示例。自动排课和发布任务与各自的待投递消息一并提交。同一方案重复提交正在运行的同类任务时返回已有任务，任务执行期间限制修改草稿。

#### 选课与候补

`src/Jiaowu.Api/Modules/CourseSelection/` 负责选课批次配置、教学班设置、学生选退课、候补、管理端代选与强制选课、批次关闭，以及选课明细、学生汇总和选课名单的查询与导出。教师教学任务、教学班名单、学生 Moodle 课程查询和 Moodle 名单导出也由该模块处理。直接引用 API 程序集的 C# 调用方需从 `Jiaowu.Api.Modules.CourseSelection.Contracts` 引用选课请求、查询及响应类型，HTTP 路由与字段名保持不变。

- 修改草稿批次的学期时，已有教学班必须与目标学期一致。开放前重新核对教学班的学期、发布状态和容量。
- 筛选候补名单时保留学生在整个教学班的候补名次。管理端导出的选课状态、选课类型和免修审批状态随请求语言显示。
- 学生选课、加入候补和自动递补共用重修资格、学分、门数与课表冲突校验。重修容量按原容量的 115% 向上取整。冲突率按候选课程节次计算，同一条排课记录的同一节次只计一次，超过 50% 时不能重修选入。管理端强制选课保留原有权限和规则。
- 学生退选、管理员退选和学籍异动释放名额时，递补与通知记录随原事务提交。候补顺序按加入时间、记录创建时间和记录 ID 依次确定。学生退选响应的 `promotedStudentId` 固定为空，管理员退选仍可查看递补学生 ID。
- 新候补处理原因按资源键和数值参数保存，读取时按请求语言展示。历史固定原因可切换语言，无法识别的历史文本保留原文。

选课批次、教学班、代选、学生选退课和候补共用可重试事务。退课释放名额、递补和相关站内通知一并提交。关闭批次时，未成功的候补和结果通知也在同一事务内处理。

#### 实验教学

`src/Jiaowu.Api/Modules/Experiments/` 管理实验项目、场次、预约与代约、参与名单和批量发布。HTTP 路由与字段名保持不变。直接引用 API 程序集的 C# 代码需从 `Jiaowu.Api.Modules.Experiments.Contracts` 引用项目、场次、代约请求和 `ExperimentPeriodOption`。

批量发布使用现有后台任务队列。只有提交人能通过 `GET /api/experiments/batch/publish-jobs/{jobId}` 查看自己的任务进度。后台执行时重新检查账号、角色、教学任务范围和各项目发布条件。任一项目不符合条件时整批不发布。发布成功时，项目状态、任务结果和站内通知一并提交。

#### 实验成绩

实验成绩的查询、评分、参与名单同步、导入导出与发布位于同一实验教学模块。审核和退回沿用审批中心命令。直接引用 API 程序集的 C# 调用方请从 `Jiaowu.Api.Modules.Experiments.Contracts` 引用实验成绩请求，从 `Jiaowu.Api.Modules.Experiments.Domain` 引用 `ExperimentGradeCalculator`。

实验成绩模板随请求语言生成，中文和英文模板可以跨语言导入。旧模板缺少的提交信息和评分项评语列保留原值。评分方案在文件解析期间发生变化时，需重新下载模板。发布时成绩单状态、课程实验成绩汇总与学生通知在同一事务内提交。

#### 审批中心查询

`src/Jiaowu.Api/Modules/Approvals/Application/Queries/` 负责待办、已办、审批进度和审计查询。通知直达和待办列表共用角色、学院、审核阶段及办理时限规则。考勤申诉需要同时指定学生和考勤表编号，部分成绩审核提供成绩单编号时需与批次匹配。已处理、无权访问或编号不匹配的待办返回 404。

审批进度接口、审批表下载和审计详情共用进度查询。审计另行检查事项类型及数据范围。HTTP 路由和字段保持兼容，直接引用 API 程序集的 C# 调用方需从 `Jiaowu.Api.Modules.Approvals.Contracts` 引用审批查询响应类型。

审批中心前端在 `web/src/modules/approvals/approvalRegistry.ts` 维护事项名称、审计选项、业务跳转和进度弹窗支持的功能。新增事项时同步核对后端进度、审计、表单与附件权限。页面展示规则不授予访问权限。已办记录、学生申请和教师成绩选项由 `web/src/modules/approvals/composables/useApprovalRecords.ts` 分别加载，已办翻页只刷新已办记录。

#### 个人申请与审批设置

`PersonalApprovalQueries` 按登录账号读取免修、缓考和课程替代申请、可选教学任务及已发布成绩。学生账号未关联学籍时返回 409。教师的成绩更正选项限本人授课的已发布成绩。直接引用 `StudentApprovalCourseOption`、`StudentApprovalGradeOption` 和 `StudentCourseSubstitutionRecord` 的 C# 代码需使用 `Jiaowu.Api.Modules.Approvals.Contracts` 命名空间。

超级管理员通过审批中心维护申请窗口和归档部门，写入由 `ApprovalSettingsCommand` 处理。窗口按 UTC 保存，包含开始时刻，不包含截止时刻，留空的一端不限时。调课草稿和处分审核不受申请窗口限制。免修、缓考、课程替代和成绩更正直接申请在写入事务内再次检查窗口。

#### 审批表与成绩更正

审批中心的 Word 审批表由 `ApprovalFormQueries` 在进度授权通过后生成，使用各事项配置的归档部门。成绩更正提交会复核授课关系或管理范围。直接提交和成绩申诉转交的学院待审通知均限定在课程所属学院。

`ApprovalReviewWriter` 为免修、缓考、课程替代和成绩更正统一记录审核人、时间、意见与决定，并将个人通知加入当前事务。成绩更正的待办查询和审核写入共用学院与阶段筛选。学院审核通过后，仅教务管理员和超级管理员可终审或驳回。范围外的申请返回 404，范围内已处理或阶段不匹配的申请返回 409。

请假、学籍异动和宿舍申请也通过 `ApprovalReviewWriter` 记录审核决定。学籍异动沿用专用状态历史和接收学院审核字段，避免重复计入已办。宿舍初审、终审和撤回均在事务内复核申请状态。退宿或换宿终审通过前会核对申请时记录的床位，床位已变化时返回 409，保留当前入住安排。没有原床位记录的历史申请仍按当前入住情况校验。

调停课、教室预约、教师开课申请、综合测评申报与申诉共用审核记录写入逻辑。调停课和教室预约的申请人通知与审核决定一并保存。教师开课申请的提交、撤回、直接分配和审核，以及综合测评申报与申诉的审核，均在可串行化事务内重新查询权限范围和状态。综合测评保留辅导员与学院两阶段审核，学院终审按实际核定分校验维度上限，未指定核定分时校验申报分。

考勤申诉、成绩申诉、实验成绩和校园报名审核也在可串行化事务内复核状态，审核事件与相关业务变更、站内通知一并提交。考勤申诉以学生和考勤表共同标识，通过后考勤状态改为 `Excused`。成绩申诉通过后发起成绩更正，仍需完成更正审批。校园报名通过后，满额进入候补，否则创建订单，免费项目直接确认。实验成绩通过或退回时，任课教师可按语言偏好查看通知。

教师开课的提交、撤回、分配和审核由 `TeacherCourseCommand` 处理，审批中心待办和审核写入共用 `TeacherCourseAccess` 的教师所属学院筛选。实验成绩的通过和退回由 `ExperimentGradeReviewCommand` 处理，按项目可见范围读取成绩单和教学任务信息，无需加载学生成绩明细。两组命令由 `ApprovalCommandTransaction` 在事务内执行，只有成功结果才会保存并提交。控制器负责入口授权、请求绑定和 HTTP 响应转换。

考勤申诉审核由 `AttendanceAppealCommand` 处理，按考勤表和学生定位记录，并核对教学任务状态和任课关系。成绩申诉的撤回和审核由 `GradeAppealCommand` 处理，待办、审核列表、表单下载中的审核人范围与审核写入共用 `GradeAppealAccess`。学生仍可下载自己的申诉表。校园报名的提交和审核由 `CampusRegistrationCommand` 处理。提交时按学生行政班所属专业核对学院，在事务中统计已确认人数，无需加载项目的全部申请。审核通过时会再次检查名额，满额时转为候补且不创建订单。

综合测评的申报和申诉审核由 `AssessmentReviewCommand` 处理，审批中心待办、综合测评待审列表和审核写入共用 `AssessmentReviewAccess`。辅导员初审限本人负责的班级，学院复核限本院，学生工作管理员保留全校范围。仅有本人数据权限的账号未关联学生档案时，批次和申诉列表均为空。申诉通过会将批次标记为待重新计算，驳回保留原计算结果。

教师开课、实验成绩、考勤申诉、成绩申诉、校园报名和综合测评的审批命令共用 `ApprovalCommandResponses` 转换 HTTP 响应。校园报名保留 `message` 错误字段和创建后的资源地址，其他模块沿用原有校验响应及冲突标题。`ApprovalCommandTransaction` 在事务回滚后清除未提交的跟踪记录。EF 检测到并发更新冲突时返回本地化的 HTTP 409，校园报名审核保留专用提示。取消和其他数据库异常继续向上层传播。

免修、缓考和课程替代审核、成绩更正、申请时间窗和归档部门设置也共用审批事务与响应转换。成绩更正和成绩申诉的角色通知随命令保存。成绩终审在事务内先保存更正后的成绩，供统计刷新读取，随后提交关联变更和通知。统计刷新失败时整个事务回滚。涉及附件的课程申请提交仍由 `CourseApplicationCommand` 管理事务，提交结果不确定时先按申请 ID 核实是否已保存，避免重复上传和通知。

`GradeModificationCommand` 在事务内处理提交、院审、终审和驳回。终审通过时通过成绩模块的 `IGradeCorrectionPolicy` 更新成绩、绩点和及格状态，关联申诉、审核记录、通知入库和统计刷新任务随事务一并提交。后台统计任务仍异步执行。

#### 模块依赖检查

模块之间通过 `Contracts` 引用对方。领域层和契约层不引用基础设施、EF Core 或应用层。查询不调用写入命令。运行 `dotnet test Jiaowu.slnx --filter FullyQualifiedName~ModuleArchitectureTests` 可检查模块源码中的命名空间、显式依赖和常见写入调用。该检查无法识别所有间接调用，涉及权限和状态的变更仍需业务测试。

## 运行要求

| 场景 | 必需环境 |
| --- | --- |
| 本地开发 | .NET SDK 11.0.101（允许同功能带补丁版本）、Node.js 26.14.0、pnpm 12.31.0；默认使用 SQLite |
| 生产部署 | ASP.NET Core Runtime 11.0（框架依赖发布）、MySQL 8.4；建议配置 HTTPS 反向代理 |
| 可选能力 | Redis（缓存与多实例会话）、RabbitMQ（后台任务）、ClickHouse（分析读模型） |
| Android 构建 | Android Studio、Android SDK；详见下方 Capacitor 指引 |

> `packages/CaptchaKit` 与 `Academic-Affairs-System.wiki` 是 Git 子模块。开发或构建前运行 `git submodule update --init --recursive packages/CaptchaKit`。离线查阅或维护 Wiki 时运行 `git submodule update --init Academic-Affairs-System.wiki`，然后打开该子模块的 [Home.md](Academic-Affairs-System.wiki/Home.md)。

## 本地开发：热更新模式

本地开发固定使用 SQLite。首次启动会自动创建空的
`src/Jiaowu.Api/data/jiaowu-dev.sqlite`，只初始化系统角色和课程分类，不再写入
演示组织、人员、课程、业务记录或内置测试账号。

```powershell
$env:SeedAdmin__UserName = 'admin'
$env:SeedAdmin__Password = '请替换为本机开发密码'
$env:SeedAdmin__DisplayName = '系统管理员'
dotnet run --project src/Jiaowu.Api
```

另开一个终端：

```powershell
Set-Location web
pnpm install --frozen-lockfile
pnpm run dev
```

访问 `http://localhost:5173`。首次创建管理员后可以清除三个
`SeedAdmin__*` 环境变量；后续账号和基础数据均通过管理界面维护。

## 本地开发：单服务模式

不需要前端热更新时，可以先把 Vue 编译进 API 的 `wwwroot`：

```powershell
pnpm --dir web install --frozen-lockfile
pnpm --dir web run build
dotnet run --project src/Jiaowu.Api
```

访问 `http://localhost:5255`。`/api` 和静态页面由同一个 ASP.NET Core 服务提供，`/base-data` 等前端路由刷新时也会回退到 `index.html`。

## Capacitor App

`web/.env.capacitor` 配置 App 使用的 HTTPS API 与公开站点地址。Capacitor 9 的 Android
工程需要 Android Studio 2026.1.4 或更新版本、JDK 21（扫码插件的 Gradle 工具链）和
Android SDK 37。iOS 工程需要 macOS 上的 Xcode 27+，最低部署版本为 iOS 16。

`web/android` 和 `web/ios` 在本地生成。首次构建先生成目标平台；已有 Capacitor 8
工程在首次同步前运行 `pnpm exec cap migrate`，并检查项目级 Gradle 或 Xcode 设置。Vue 的
构建通过 `typescript-native-bridge` 调用 TypeScript 7 编译引擎，继续用 `vue-tsc`
检查单文件组件。

```powershell
Set-Location web
pnpm install --frozen-lockfile
pnpm run build:capacitor
pnpm exec cap add android # 仅在尚未生成 Android 工程时运行，iOS 对应 pnpm exec cap add ios
pnpm run cap:sync
pnpm run cap:open:android
```

学生在 App 的“我的考勤”中可调用原生相机扫描教师展示的签到二维码；二维码由服务端
签名、每 10 秒刷新并在 20 秒后失效，扫码后先显示课程和签到时限，仍需学生确认才
提交。教师可直接在手机 App 发起定位签到，以教师手机的原生精确位置作为签到点；
教室电脑没有定位模块时不影响该流程。服务端校验课程名单、签到时间、距离和定位精度，
并记录签到设备摘要、IP、失败次数和异常频率，供任课教师在考勤明细中复核。Android
最低版本为 API 26；相机和精确位置权限均按需申请。

### Web/PWA 应用

浏览器通过 HTTPS 打开系统后，可使用浏览器的“安装应用”功能将平台固定到桌面或
开始菜单。PWA 会缓存应用界面与静态资源；接口请求始终走网络，不会离线缓存登录态、
成绩或其他业务数据。发现新版本时由用户确认刷新，避免正在填写表单时被强制中断。
Capacitor Android 构建会自动禁用 PWA Service Worker，仍使用原生能力和独立的 OTA
更新流程。

### App 前端热更新

App 内置自建 OTA 更新器。它只更新 `dist` 中的 HTML、JavaScript、CSS 和静态资源；
新增或升级 Capacitor 插件、修改原生权限、Android/iOS 工程或原生版本号时，仍必须
重新构建并安装 App。首次启用更新器也需要发布一次包含更新插件的新 App，之后普通
前端修复不再需要重新打包。

发布包含 Capacitor 9 的原生安装包时，先提高原生版本号，并使用该版本号登记对应的
OTA 版本，避免仍运行 Capacitor 8 的 App 收到新原生插件对应的前端包。

生成更新 ZIP：

```powershell
Set-Location web
pnpm install --frozen-lockfile
pnpm run ota:package
```

ZIP 会生成到 `.artifacts/app-updates`，根目录直接包含 `index.html`，其版本固定取自
`versions.props` 的 `JiaowuFrontendVersion`（传入 `--version` 时也必须一致）。使用
SuperAdmin 进入“运维与审计 → App 前端热更新”，上传 ZIP，填写目标平台、通道和
兼容的原生版本后先保存为草稿，再执行发布。当前 Android 工程的 `versionName` 为
`2.6.0`，因此对应更新包的“兼容原生版本”应填写 `2.6.0`。

App 每次启动、网络恢复以及从后台回到前台时，都会向 `/api/app-updates/latest` 检查版本，
在后台下载并校验服务端提供的 SHA-256。下载完成后，用户可在常驻提示中确认立即重新加载；
若选择稍后，切到后台或下次启动时自动切换，并保留当前页面地址。
新资源若未能成功启动，原生更新器会自动回滚。再次发布
已归档版本即可回滚正式通道；不同原生版本、Android/iOS、测试/正式通道彼此隔离。
更新版本元数据和 ZIP 保存在数据库中，部署新服务端版本前必须先执行
`--migrate-only`。

### Android 开屏、快捷入口与桌面组件

Android App 在系统静态启动页之后显示智能问候：优先使用当前登录姓名和春节、端午、
中秋、国庆等节日文案，其次按早上、中午、下午和晚上展示问候；轻触可立即跳过，并
遵守系统“减少动画”设置。

长按 App 图标提供“我的课表、考试安排、课堂签到、消息中心”四个快捷入口。“课堂
签到”会按当前角色将学生带到扫码/定位签到，将教师带到发起签到。桌面组件提供“今日
课表”和“近期考试”，展示 App 最近一次成功加载并安全写入 Android 本地缓存的数据；
退出账号时会清空组件，跨日且尚未打开 App 刷新时不会继续展示过期的今日课表。

原生 Java、清单和组件资源模板保存在 `web/native/android`。每次运行
`pnpm run cap:sync` 后，`configure-capacitor.mjs` 会把模板同步到被 Git 忽略的
`web/android` 生成目录。上述能力涉及 Android 原生代码，首次加入或以后修改时必须
重新构建 App，不能通过前端 OTA 单独下发。

### 邮件与 Web Push 通知

消息中心的站内通知始终立即写入数据库；用户可以另外启用邮件和浏览器 Web Push，并按
时区设置静默时段。外部渠道由后台投递器异步处理，保留等待、重试、送达、失败或未配置
等记录，外部服务故障不会回滚或丢失站内消息。Web Push 仅接受配置允许的标准 HTTPS
浏览器推送端点，不能被用作任意外连地址。

邮件和 Web Push 默认关闭。生产环境通过 `.env.example` 中的
`NotificationDelivery__Email__*` 与 `NotificationDelivery__WebPush__*` 配置 SMTP 和
VAPID 密钥；私钥、SMTP 密码不得写入 `appsettings.json` 或提交到仓库。启用 Web Push
还要求站点使用 HTTPS。这里的 Web Push 面向浏览器/PWA；Capacitor 原生 Android/iOS
推送仍需各平台的 FCM/APNs 凭据与原生插件，不能把浏览器验收视为原生推送验收。

### 导入与数据质量中心

校级、院级教务管理员可从“组织与权限 → 导入与数据质量”查看 Excel 导入批次和
当前权限范围内的数据质量扫描。基础数据、课程、教师/学生档案、用户与权限四类导入
会先执行完整预检，展示预计新增/更新数量，确认后才在原子事务中正式写入；考勤、成绩、
实验成绩、其他考试、体测、宿舍、校园钱包和学费等既有导入也统一记录批次结果。

批次记录只保存文件名、大小和 SHA-256 指纹，不保存包含个人信息的原始 Excel；失败批次
可下载逐行错误文件。通用回滚默认关闭，因为部分导入会更新既有正式数据、账号角色或密码，
没有逐字段快照时自动反向写入并不安全。需要纠正时应修复源数据后重新预检导入，正式业务
的撤销继续使用各模块已有的审核、归档或更正流程。

### Passkey 登录

用户可在“个人账户”中通过当前密码确认后添加、命名和撤销 Passkey，并在登录页直接使用
设备锁屏、指纹或安全密钥完成无用户名 WebAuthn 登录。新增凭据强制为可发现凭据，登录选项
不接收账号名，也不返回账号对应的凭据列表，避免形成账号或 Passkey 枚举接口。挑战只保存
令牌哈希，五分钟内有效且通过数据库条件更新保证只能消费一次；私钥始终保留在认证器中。
密码、TOTP 与统一身份认证继续作为独立登录和恢复入口。

生产环境默认关闭 Passkey。启用前必须通过 `Passkeys__RelyingPartyId` 和
`Passkeys__Origins__*` 固定配置最终 HTTPS 域名，不能依据请求头动态推断；多域名部署应
分别确认 RP ID 的域后缀关系。Capacitor 原生凭据管理器仍属于单独的设备端集成，Web
页面构建或浏览器验收不能替代 Android/iOS 真机验收。

## MySQL 8.4 生产部署

非 Development 环境只允许使用 MySQL。构建发布包与数据库配置相互独立：
`dotnet publish` 不需要数据库连接串、JWT 密钥或生产环境变量，也不会把这些配置写入发布包。
它会自动执行 `pnpm install --frozen-lockfile` 和 `pnpm run build`，并将 Vue 静态文件放入发布目录的
`wwwroot`：

```powershell
dotnet publish src/Jiaowu.Api -c Release -o .artifacts/publish
```

如需在特殊流水线中跳过自动前端构建，可传入 `-p:BuildFrontendOnPublish=false`。

将发布包复制到目标服务器后，把发布包中的 `.env.example` 复制为 `.env`，并填写
真实配置。应用会在启动时自动读取**可执行文件所在目录**的 `.env`：

```powershell
$copyParams = @{
    LiteralPath = '.artifacts\publish\.env.example'
    Destination = '.artifacts\publish\.env'
}
Copy-Item @copyParams
```

`.env` 使用 `KEY=VALUE` 格式，允许空行、以 `#` 开头的注释、可选的 `export` 前缀，
以及单引号或双引号值。双引号值支持 `\n`、`\r`、`\t`、`\\` 和 `\"`；不执行变量
替换或命令。真实进程环境变量的优先级高于 `.env`，因此 Windows 服务、Docker、
Kubernetes 或密钥管理系统仍可覆盖文件中的值。

如需把配置文件放到其他位置，通过 `JIAOWU_ENV_FILE` 指定绝对路径；相对路径按进程
当前工作目录解析。显式指定但文件不存在、行格式错误或引号没有闭合时，应用会拒绝
启动。不要把真实 `.env` 提交到仓库或打进发布包；Linux/macOS 建议设置权限
`chmod 600 .env`，Windows 应通过 ACL 只允许服务账号和管理员读取。连接串中的证书
路径必须是运行服务器上的实际路径。

### Moodle 课程链接

管理员可在“教学任务”列表中为有管理权限的教学班选择“关联 Moodle”，粘贴已有 Moodle 课程的 HTTPS 地址；清空并保存可解除关联。多个教学班可以关联同一课程。教师在“选课名单”中选择本人已发布或已归档的教学班后，可点击“进入 Moodle 课程”。

手动关联只保存链接，不检查课程是否存在，也不创建 Moodle 账号、同步名单或自动登录。教师须在 Moodle 中已有对应课程的访问权限；如需单点登录，需要分别配置两边的身份认证。部署升级时需应用数据库迁移。

需要让同一学期、同一课程下的多个教学班共用 Moodle 课程时，可使用“批量绑定 Moodle 链接”。预览会列出将绑定及跳过的数量，保存只写入有管理权限、已发布且尚未关联的教学班。“导出课程 Moodle 名单”可按学期和课程汇总已发布教学班的有效名单，按教学班编号生成 Moodle 分组，也可选含教师。CSV 导入使用 Moodle 中已有的课程简称，并选择仅更新现有用户。

Moodle CSV 的列名和自动分组名称（如 `教学班 2026-CS101-01`）不随界面语言变化，以便重复导入时匹配原分组。导出时，人员编号、课程简称、角色或分组字段若以 `=`、`+`、`-`、`@` 开头，或含换行符、制表符，系统会拒绝导出并提示检查。

管理员可对已发布且尚未关联的教学任务批量匹配或创建 Moodle 课程：系统优先检查旧版本创建的课程，再按教学任务编号匹配 Moodle 课程 ID 号码（idnumber）；未找到时创建隐藏空课程，idnumber 设置为教学任务编号。服务端配置 `Moodle__BaseUrl`（HTTPS Moodle 根地址，可含子路径）和 `Moodle__Token`（Moodle Web 服务令牌）后显示按钮。请通过环境变量或密钥管理器提供令牌，不要提交到仓库。Moodle 需要启用 REST Web 服务并为服务账户提供 `core_course_get_courses_by_field`、`core_course_create_courses` 及相应分类创建、隐藏课程查看权限。旧版自动创建课程继续使用原有标识和链接；手动关联仍支持多个教学班共用课程。师生名单需另行导入。

建议在 Moodle 按“学院 → 学期”建立分类。校级教务管理员在“教学任务 → Moodle 分类映射”中，为每个课程所属学院和开课学期填写对应的 Moodle 学期子分类数字 ID。公共课也使用课程所属学院。新建或复制课程必须有映射；匹配到已有课程不需要映射，也不会移动其分类。升级后需应用数据库迁移并配置映射，即使旧环境设置了 `Moodle__CategoryId` 也不会作为教学任务的回退分类。修改映射不会移动已关联课程。

配置 `Moodle__TeacherRoleId` 并为服务账户提供 `core_user_get_users_by_field`、`enrol_manual_enrol_users` 和相应用户查询、手动选课及角色分配权限后，管理员可在已关联的教学任务中同步授课教师。教务工号须与 Moodle 用户名一致；系统先检查所有教师账号，再加入课程，不会自动创建账号或移除 Moodle 中已有的教师。课程需启用 Moodle 手动选课方式。

Moodle 用户名使用工号或学号的小写形式，例如教务工号 `T001` 对应 Moodle 用户名 `t001`；同步时自动转换，教务系统中的原编号不变。如果同一名单的编号转换后重复，系统会拒绝同步并要求核对账号。

任课教师也可在“选课名单”中对本人已发布教学班匹配或创建 Moodle 课程、同步授课教师及导入学生。教师复制历史课程时，来源限于本人曾任教且已在教务系统关联的 Moodle 数字 ID 链接；编号链接需要先由管理员改为对应数字 ID 链接才能作为教师复制来源。教师同步不会自动完成全部步骤，课程创建、教师同步和学生导入分别发起。

配置 `Moodle__StudentRoleId` 后，有管理权限的管理员或该教学班的任课教师可将当前教学班名单导入 Moodle，学号须与 Moodle 用户名一致。名单包括行政班关联和正式选课学生，排除学籍异动限制；导入是增量操作，不会自动移除退课学生或创建账号。导入前应确认选课名单，名单变化后可重复导入；需要撤销访问时须在 Moodle 中处理。

管理员也可输入 Moodle 历史课程的数字 ID 来复制课程；需要启用 `core_course_duplicate_course`、`core_course_update_courses` 并授予来源课程备份和目标分类恢复、课程更新权限。复制成功后写入教学任务编号作为课程 ID 号码，不包含旧用户及其数据。复制或更新编号超时、失败时，Moodle 可能留下未完成课程；须先在 Moodle 检查结果并处理，再手动关联，不应直接认定复制成功。

### Keycloak 单点登录（可选）

系统支持 Keycloak 的 OpenID Connect 授权码流程。Keycloak 只负责验证身份；账号是否
启用、角色和学院数据范围仍以本系统 Identity 数据为准。首次 SSO 登录会用
`preferred_username`（可通过 `Sso__UserNameClaim` 修改）优先匹配已有登录账号并记录
外部账号绑定。如果 Keycloak 用户名与平台账号不同，认证后会进入账户绑定页，用户
需要再输入一次现有平台账号和密码；验证成功后建立永久绑定并直接登录。绑定不会
自动创建本地账号、修改人员档案或从 Keycloak 导入高权限角色。同一 Keycloak 身份不能
绑定多个本地账号，同一本地账号也不能绑定多个 Keycloak 身份。原账号密码登录和学生
自助激活入口不受影响。

在 Keycloak 中创建 OpenID Connect 客户端，并至少配置：

- Valid redirect URI：`https://jiaowu.example.edu.cn/signin-keycloak`
- Valid post logout redirect URI：`https://jiaowu.example.edu.cn/*`（若后续启用 Keycloak 全局退出）
- Standard flow：开启；Implicit flow：关闭；PKCE：`S256`

然后在 `.env` 中配置：

```dotenv
Sso__Enabled=true
Sso__DisplayName=学校统一身份认证
Sso__Authority=https://sso.example.edu.cn/realms/mingxu
Sso__ClientId=jiaowu-web
Sso__ClientSecret=REPLACE_WITH_KEYCLOAK_CLIENT_SECRET
Sso__UserNameClaim=preferred_username
Sso__RequireHttpsMetadata=true
Sso__LinkExistingUsersByUserName=true
Sso__FrontendBaseUrl=https://jiaowu.example.edu.cn
Sso__CallbackUrl=https://jiaowu.example.edu.cn/signin-keycloak
```

前后端同域时 `Sso__FrontendBaseUrl` 可以留空。本地 Vite 开发默认回到
`http://localhost:5173`，Keycloak 测试客户端需同时允许
`http://localhost:5255/signin-keycloak`。`Sso__CallbackUrl` 是应用实际发送给 Keycloak
的 `redirect_uri`，必须与客户端的 Valid redirect URI 完全一致；建议生产环境始终显式
配置它，避免反向代理导致 scheme 或 host 推导错误。个人账户页的“管理员配置参考”也会
显示当前生效的完整回调地址。多实例部署应配置 Redis，以便任意实例都能兑换两分钟内
有效、使用后即删除的 SSO 登录码及五分钟内有效的绑定意图。

Android App 使用系统浏览器完成 Keycloak 登录，再通过 `https://eis.biss.click/sso/callback`
或 `/sso/bind` 的 Android App Link 回到应用；Keycloak 的 Valid redirect URI 仍然只配置
`Sso__CallbackUrl`（即 `/signin-keycloak`），不要配置 `mingxu://`。正式发布前，将 Play
App Signing 证书的 SHA-256 指纹写入 `web/public/.well-known/assetlinks.json`，并确保该文件
以 `application/json` 在 `https://eis.biss.click/.well-known/assetlinks.json` 可匿名访问。当前
配置的包名为 `edu.mingxu.jiaowu`；站点域名或正式签名证书变更时必须同时更新此文件和 Android
Manifest 后重新签名发布 APK/AAB，此类变更不能通过 OTA 下发。

本机通过 Android Studio 或 `cap run` 安装的 debug APK 使用不同的调试证书；其 SHA-256 也已
列在 `assetlinks.json` 中，仅用于本机调试。若改用其他机器、其他 JKS 或直接签名的 release APK，
必须把该 APK 实际签名证书的 SHA-256 一并加入后重新部署站点。

用户登录后可从页面右上角进入“个人账户”，主动绑定或解除 Keycloak 账号。主动绑定先
使用当前 JWT 创建五分钟有效的一次性绑定意图，再跳转 Keycloak；回调只能绑定到发起该
意图的本地账号。解绑需要再次验证本地密码，避免仅凭未锁屏的登录会话解除身份关联。

### Linux systemd 服务

仓库提供 [`deploy/systemd/jiaowu.service`](deploy/systemd/jiaowu.service)，适用于
使用 systemd 的 Linux 发行版。示例假定自包含发布包位于 `/opt/jiaowu`，服务使用
无登录权限的 `jiaowu` 账号。程序会自动读取 `/opt/jiaowu/.env`，因此服务单元没有再
配置 `EnvironmentFile=`。

以 Debian/Ubuntu 为例，先创建账号并设置文件权限：

```bash
sudo useradd --system \
  --home-dir /opt/jiaowu \
  --shell /usr/sbin/nologin \
  jiaowu

sudo chown -R root:jiaowu /opt/jiaowu
sudo chmod 0750 /opt/jiaowu
sudo chmod 0750 /opt/jiaowu/Jiaowu.Api
sudo chmod 0640 /opt/jiaowu/.env
sudo install -d \
  --owner=jiaowu \
  --group=jiaowu \
  --mode=0700 \
  /var/lib/jiaowu/backups
sudo apt-get install default-mysql-client
```

如果账号已存在，`useradd` 会报错，可以跳过该命令。RHEL 系发行版的 `nologin` 通常
位于 `/sbin/nologin`，请按服务器实际路径调整。如果连接串使用私有 CA，还要确保
`jiaowu` 组对 `SslCa` 指向的证书文件具有读取权限。首次启动前，先停止旧实例，并以
服务账号执行迁移；仅专用空演示库需要执行第二条灌数命令：

```bash
sudo -u jiaowu /opt/jiaowu/Jiaowu.Api --migrate-only

sudo -u jiaowu /opt/jiaowu/Jiaowu.Api \
  --seed-demo-data \
  --confirm-production-demo-data
```

演示数据成功后，从 `/opt/jiaowu/.env` 删除临时的 `SeedAdmin__*` 配置。随后安装并
验证服务单元：

```bash
sudo install \
  --owner=root \
  --group=root \
  --mode=0644 \
  deploy/systemd/jiaowu.service \
  /etc/systemd/system/jiaowu.service

sudo systemd-analyze verify /etc/systemd/system/jiaowu.service
sudo systemctl daemon-reload
sudo systemctl enable --now jiaowu.service
```

查看状态、实时日志和数据库就绪探针：

```bash
sudo systemctl status jiaowu.service --no-pager
sudo journalctl --unit=jiaowu.service --follow
curl --fail http://127.0.0.1:8080/health/ready
```

更新程序时应先 `sudo systemctl stop jiaowu.service`，替换发布文件并执行
`--migrate-only`，确认迁移成功后再运行 `sudo systemctl start jiaowu.service`。
服务以失败重启策略运行，但不会在正常退出或管理员主动停止后自行拉起。

数据库应明确使用 `utf8mb4`；MySQL 8.4 的默认排序规则为
`utf8mb4_0900_ai_ci`。新建数据库时可执行：

```sql
CREATE DATABASE `jiaowu`
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_0900_ai_ci;
```

首次部署或版本升级时，从 `.env` 复制一份不纳入版本控制的 `.env.migrate`，只将
连接串改成具备 DDL 权限的迁移账号，然后单独执行迁移：

```powershell
$env:JIAOWU_ENV_FILE = (Resolve-Path -LiteralPath '.artifacts\publish\.env.migrate').Path
& '.artifacts\publish\Jiaowu.Api.exe' --migrate-only
```

迁移成功后删除 `.env.migrate`，清除 `JIAOWU_ENV_FILE`，应用便会读取发布目录中的
`.env`；其中应配置仅具备应用所需 DML 权限的运行账号：

```powershell
Remove-Item -LiteralPath 'Env:JIAOWU_ENV_FILE'
& '.artifacts\publish\Jiaowu.Api.exe'
```

`Database:ApplyMigrationsOnStartup` 默认关闭。普通启动会检查待执行迁移并在架构落后时
直接失败，避免多实例同时执行 DDL。只有明确接受启动期 DDL 风险的单实例部署才应将
`Database__ApplyMigrationsOnStartup` 设为 `true`。

生产环境不会创建默认管理员。首次部署可以临时配置
`SeedAdmin__UserName`、`SeedAdmin__Password` 和 `SeedAdmin__DisplayName`，
账号创建后立即移除这些配置。

### 独立的生产演示环境

如需验证 Production 配置和 MySQL 8.4 部署链路，请新建专用的空数据库（例如
`jiaowu_demo`），不要向准备承载真实业务的数据库插入演示数据。先按前述步骤执行
`--migrate-only`，停止该环境的应用实例，再从 `.env.example` 复制并编辑
`.env.demo`，配置演示数据库、运行账号和临时管理员：

```powershell
$env:JIAOWU_ENV_FILE = (Resolve-Path -LiteralPath '.artifacts\publish\.env.demo').Path
& '.artifacts\publish\Jiaowu.Api.exe' --seed-demo-data --confirm-production-demo-data
Remove-Item -LiteralPath 'Env:JIAOWU_ENV_FILE'
```

该命令仅允许在非 Development 环境运行，且必须同时提供确认参数。它会再次检查迁移
状态，只在没有校区、学院、专业、班级、师生、课程、学期、教室和教学任务等业务数据
的空库中写入；检测到任何已有业务数据都会直接终止。写入完成后命令退出，不会启动
Web 服务，也不会在以后启动时自动补写或重复写入。

演示数据包含校区、学期、教学楼与教室、16 个学院/教学单位、52 个专业、104 个行政班、
128 名教师、3,640 名学生、148 门课程和授课资格，不包含内置通用密码或学生/教师登录
账号。演示数据 DML 在一个事务中提交，失败会回滚；迁移 DDL 必须保持为前置独立步骤，
因为 MySQL 8.4 的 DDL 会触发隐式提交。参见
[MySQL 8.4 事务说明](https://dev.mysql.com/doc/refman/8.4/en/commit.html)和
[隐式提交语句清单](https://dev.mysql.com/doc/refman/8.4/en/implicit-commit.html)。

生产数据库使用 MySQL 专用 EF Core 迁移。部署前先恢复仓库工具并检查迁移：

```powershell
dotnet tool restore
dotnet ef migrations list --no-connect --project src/Jiaowu.Api --startup-project src/Jiaowu.Api
```

不要使用当前提供程序生成的 `dotnet ef migrations script --idempotent` 作为 MySQL
部署脚本；其条件块不是 MySQL 8.4 可直接执行的语法。应使用上述
`--migrate-only` 入口，或在明确知道目标迁移状态时生成非幂等脚本并先做备份。
MySQL 的 DDL 会隐式提交，迁移不能依赖外层事务整体回滚。

SQLite 只用于本地开发：新库通过 `EnsureCreated` 建立，已有开发库通过轻量、版本化的
本地升级脚本补齐结构，不需要手动删除数据文件。SQLite 文件不能用于生产。

服务探针：

- `/health/live`：只检查进程存活。
- `/health`、`/health/ready`：实际检查数据库连接，失败时返回 HTTP 503。
- `/health/cache`：检查可选 Redis；未配置 Redis 时返回 `disabled`，Redis
  故障不会影响数据库就绪探针。
- `/health/messaging`：检查后台任务传输；单机内存队列返回 `memory`，启用
  RabbitMQ 时实际检查代理连接，同时返回各 Outbox 状态的积压数、过期租约数和
  最老未完成任务的等待时间。

### 查询缓存与 Redis

应用使用 HybridCache 统一管理进程内一级缓存和可选 Redis 二级缓存。目前缓存范围为
学生激活/基础数据选项、匿名可访问的已发布课表、仪表盘以及统计分析摘要。统计缓存键
包含有效数据范围、学院和规范化筛选条件，避免跨学院复用；统计 Excel 导出仍实时查询。
选课容量、成绩写入、考勤、审批、通知未读数、权限和后台任务状态仍直接以 MySQL 为准。

不配置 `ConnectionStrings__Redis` 时，开发和单机部署仍使用进程内缓存，不要求安装
Redis。生产环境使用 Redis 时，通过环境变量配置连接串，例如：

```text
ConnectionStrings__Redis=redis.internal:6380,user=jiaowu,password=REPLACE_ME,ssl=true,abortConnect=false
```

仪表盘和统计摘要默认在 Redis 中缓存 3 分钟、进程内缓存 30 秒，可分别通过
`Cache__AnalyticsExpirationMinutes` 和 `Cache__AnalyticsLocalExpirationSeconds`
调整。该类汇总采用短 TTL 控制数据新鲜度，不要求每个业务写入点同步清理缓存。

共享二级缓存启用时，应用按环境和标签维护版本。各实例在本地最多缓存版本 5 秒，版本过期后首次访问需要读取共享版本。
标签失效后，其他实例已经缓存的结果可能短暂可见。版本刷新后旧数据不再命中，并按原有效期清理。单机内存缓存不增加版本读取。
滚动升级期间旧实例仍沿用原来的标签机制，所有实例升级完成后才能按新机制刷新。

Redis 只作为可丢弃的查询缓存。缓存读取连接失败或超时时应用回源数据库，写缓存超时时直接返回已取得的结果。
业务查询本身的异常原样向上传递。标签失效失败时记录警告，缓存可能在有效期内继续返回旧数据。普通启动和
`/health/ready` 不依赖 Redis；可以单独检查 `/health/cache`。缓存键自动包含运行环境，
同一 Redis 可以安全承载 Development、Staging 和 Production，但生产环境仍建议使用
独立实例、私有网络、ACL 和 TLS。

`compose.example.yml` 包含不暴露宿主机端口的 Redis 服务，限制为 256 MB 并使用
`allkeys-lfu` 淘汰策略，不启用持久化。`compose.app.example.yml` 不创建 Redis；
如需连接外部 Redis，在 `.env` 中配置上述连接串即可。

### 慢接口与慢查询基线

后台任务通过 `Jiaowu.BackgroundJobs` ActivitySource 提供 `background.publish` 和
`background.process` 两段追踪。可在外部 OpenTelemetry 采集配置中订阅该源。启用监听时，
内存队列和 RabbitMQ 消息可携带 W3C `TraceParent`。旧消息或无效上下文仍按原规则处理。
追踪始于 Outbox 发布，不关联原始 HTTP 请求。标签仅记录任务类型、传输方式及处理结果，
不传递用户信息、消息正文或异常内容。默认不开启导出。可设置 `Observability__JobOtlpEndpoint=https://collector.example.org/otlp`，
并保持 `Observability__Enabled=true`。使用 OTLP HTTP/protobuf，自动追加 `/v1/traces` 与 `/v1/metrics`。
只接受 HTTPS 或回环 HTTP 基址，不在地址中携带凭据、查询参数或片段。服务名沿用 `Observability__ServiceName`。
只订阅上述后台任务源，不导出应用日志、HTTP 请求或 SQL。使用外部自动采集时避免重复订阅。
迁移与演示数据初始化命令不启动导出。

启用 `Observability` 后，会为每个 `/api` 请求写入结构化的
方法、路径、终结点、状态码、耗时和请求号；超过阈值或返回 5xx 的请求会提升为 Warning。
EF Core 数据库命令超过阈值时同样写入查询名称、SQL 模板哈希、数据库类型、耗时和相同的
请求号。用日志平台按 `DurationMs` 聚合即可得到真实的 P50/P95/P99 和慢接口排行。

```text
Observability__Enabled=true
Observability__ServiceName=jiaowu-api
Observability__LogAllApiRequests=true
Observability__SlowRequestThresholdMilliseconds=1000
Observability__SlowQueryThresholdMilliseconds=500
```

为关键 EF 查询添加 `TagWith("模块.查询名")` 后，慢 SQL 日志会直接显示稳定名称；无标签
查询只显示操作类型和 SQL 模板哈希。默认 `Observability__IncludeSqlText=false`，不会把
SQL 模板、参数值或连接串写入日志。仅在受控诊断窗口内临时启用 SQL 模板记录，并限制日志
访问权限与保留时间。

应用侧请求号用于关联接口和查询名称；生产 MySQL 还应由数据库管理员启用慢查询
日志，并将 `long_query_time` 设为与应用阈值一致。先按查询哈希/标签汇总高频慢查询，再
对脱敏后的 `SELECT` 在测试库或只读副本执行 `EXPLAIN ANALYZE`，根据实际扫描行数和循环
次数决定是否补组合索引或改写投影。`EXPLAIN ANALYZE` 会真实执行语句，不能直接用于生产
写操作。参考 [MySQL 慢查询日志](https://dev.mysql.com/doc/refman/8.0/en/slow-query-log.html)
和 [MySQL 8.4 EXPLAIN](https://dev.mysql.com/doc/refman/8.4/en/explain.html)。

如部署环境另行提供 Prometheus 兼容指标源，超级管理员仍可在“组织与权限 → 运维与审计 →
系统性能”查看其汇总数据。该页面只读查询外部指标源，浏览器不会接触其地址或令牌；结果
默认缓存 30 秒。后台任务的 OTLP 导出与该指标源的只读查询独立配置。

```text
PerformanceReporting__Enabled=true
PerformanceReporting__PrometheusBaseUrl=https://prometheus.example.edu.cn/
PerformanceReporting__BearerToken=REPLACE_WITH_READ_ONLY_TOKEN
PerformanceReporting__GrafanaBaseUrl=https://grafana.example.edu.cn/
PerformanceReporting__CacheSeconds=30
PerformanceReporting__TimeoutSeconds=10
```

`PrometheusBaseUrl` 必须指向可访问 `/api/v1/query` 和 `/api/v1/query_range` 的
Prometheus 兼容接口，令牌应仅具有查询权限。未启用、未配置或指标源暂时不可用时，页面
会显示明确的空状态，不会改查业务数据库或拖慢正常请求。若 Collector/Prometheus 对
指标名或 `service_name` 标签做了转换，可通过 `PerformanceReporting` 下对应的
`*MetricName` 和 `ServiceNameLabel` 配置项适配，无需改前端。

### ClickHouse 分析读模型

ClickHouse 仅用于考勤、操作审计和成绩趋势的多维聚合，MySQL 仍是所有教务业务的唯一写入源。默认关闭；启用后，后台工作器以可重试的滚动窗口投影 MySQL 当前事实到 `ReplacingMergeTree` 表，重复投递不会改变读结果。

生产环境请为分析库创建独立账号，并限制其只能访问 `ClickHouseAnalytics__Database`。推荐通过 HTTPS 或内网连接：

```ini
ClickHouseAnalytics__Enabled=true
ClickHouseAnalytics__Endpoint=https://clickhouse.example.edu.cn:8443
ClickHouseAnalytics__Database=jiaowu_analytics
ClickHouseAnalytics__UserName=jiaowu_analytics
ClickHouseAnalytics__Password=REPLACE_WITH_A_STRONG_PASSWORD
```

分析概览通过 `GET /api/clickhouse-analytics/overview` 提供；学院管理员只能读取本学院的考勤和成绩趋势，跨学院的操作审计仅对全校数据范围角色开放。ClickHouse 暂时不可用时，业务写入不会失败，工作器会在下一个周期重试。

### 运行模式

默认 `BackgroundJobs__Role=Combined`，原来的启动命令、进程数与端口保持不变。
需要单独运行后台任务时，用同一发布包启动两个进程，按以下顺序切换。

1. 按原流程运行 `--migrate-only`，停止旧的 Combined 实例。两个进程使用同一数据库、插件版本、授权配置、共享文件存储与缓存配置。
2. 设置 `BackgroundJobs__Role=Api` 启动 Web 服务，等待初始化和 `/health/ready` 成功。该进程保留插件激活协调和任务入库，不启动定时任务、Outbox 发布器、消费者或插件后台任务。
3. 设置 `BackgroundJobs__Role=Worker` 启动同一程序。后台进程不建库、不迁移、不初始化账号。仅映射 `/health/live`、`/health/ready` 和 `/health/messaging`，默认监听回环随机端口。可指定 `BackgroundJobs__WorkerHealthPort=5266`，避免与 API 冲突。不要向公网转发该端口。
4. 检查 Worker 的消息健康状态和运维台积压变化。回退时停止 Worker 和 Api，恢复 Combined 启动，保留原数据库及 Outbox。

拆分时定时任务只运行一份，先部署一个 Worker。两个进程应配置同一 Redis 或关闭查询缓存，防止各自的本地缓存失效不同步。
单 Worker 可在进程内投递，跨进程交接依靠数据库 Outbox。多实例生产环境使用相同的 RabbitMQ 队列配置。
API 和 Worker 可分别指定遥测服务名。迁移和演示数据命令仍按原一次性流程退出。

### 隔离环境的任务联调

使用单独的 MySQL、Redis 和 RabbitMQ 测试实例。不要指向生产或共享服务。仅在测试进程设置以下变量。

| 变量 | 用途 |
| --- | --- |
| `JIAOWU_REQUIRE_JOB_INFRASTRUCTURE=1` | 在现有 MySQL 验收中启用任务联调，缺少配置时测试失败 |
| `JIAOWU_TEST_MYSQL` | 允许创建和删除随机验收库的测试连接，沿用 MySQL 验收流程 |
| `JIAOWU_TEST_REDIS` | 单个回环 IP 的 StackExchange.Redis 测试连接 |
| `JIAOWU_TEST_RABBITMQ` | 使用回环地址和独立测试账号的 AMQP URI，显式指定端口，使用默认虚拟主机 |

执行 `dotnet test Jiaowu.slnx -c Release --filter FullyQualifiedName~LiveMySqlAcceptanceTests`。
验收使用独立服务容器验证 Redis 标签失效、MySQL 过期租约回收、先投递再启动 RabbitMQ 消费者，以及失效账号不能发布考试计划。
数据库、交换机和队列使用随机名称并在结束时清理，Redis 测试键使用独立前缀并自动过期。普通回归默认不连接这些服务。

### 后台任务与 RabbitMQ

自动排课、课表发布和补考自动生成使用数据库 Outbox 保存任务消息。创建业务任务与
Outbox 消息在同一次 MySQL 提交中完成，后台发布器再将消息投递给任务 Worker；重复
投递通过 Outbox 处理租约和唯一任务键抑制。任务状态表仍是前端查询进度与错误信息的
唯一来源。

开发和单机部署默认使用有界进程内队列，不需要 RabbitMQ：

```text
BackgroundJobs__Transport=InMemory
```

多实例生产部署应切换为 RabbitMQ，并配置独立账号、虚拟主机和 TLS：

```text
BackgroundJobs__Transport=RabbitMq
BackgroundJobs__AutomaticScheduleConcurrency=1
BackgroundJobs__SchedulePublishConcurrency=1
BackgroundJobs__MakeupExamAutoConcurrency=1
BackgroundJobs__ExamArrangementConcurrency=1
RabbitMq__HostName=rabbitmq.example.edu.cn
RabbitMq__Port=5671
RabbitMq__UserName=jiaowu
RabbitMq__Password=REPLACE_WITH_A_STRONG_PASSWORD
RabbitMq__VirtualHost=/jiaowu
RabbitMq__UseTls=true
RabbitMq__TlsServerName=rabbitmq.example.edu.cn
```

RabbitMQ 传输使用持久消息、发布确认、手动消费确认、每种任务独立队列和死信队列。
默认创建 Quorum Queue，重任务的消费者预取数为 1。三类任务各自至少有一个消费者，
因此不同类型的任务不会再互相阻塞；单类任务的并发度可独立设置为 1-16。自动排课
通常最消耗 CPU，建议先保持为 1，再根据 CPU、数据库连接池和任务等待时间逐级调到
2 或 3；不要只提高预取数。

启动时会为缺少 Outbox 记录的排队中或运行中的毕业资格、学位草稿计算任务补建消息。
内存队列重启只重投已发送的消息，保留有效租约。两种队列对过期的发布和处理租约均重新投递，
允许重复到达，消费者通过数据库条件更新领取任务。清理时再次核对完成状态和时间，保护重新计算的批次。

发布失败后，同一条消息分别等待 5、10、20、40 秒，之后每次最多等待 60 秒。等待期限存入 Pending 消息的
`LeaseExpiresAt`，其他到期消息可以先行投递。内存消费失败后由 Outbox 在 2 秒后重投，消费者不再向自身队列写回。
运维台显示积压和最近重试时间。具有运维查看与管理权限的用户可确认后立即回收已过期的发布和处理租约
（`POST /api/operations/jobs/recover-expired`）。接口返回重新排队的数量，保留尝试次数，不提前结束退避，也不重新执行已完成或达到上限的任务。
队列健康检查的 `backlog.pending` 包含等待中的消息，`deferredPending` 和 `nextRetryAt` 分别表示等待数量与最近的重试时间（UTC）。

Outbox 租约恢复改为按维护周期执行，避免积压发布时每条消息都额外扫描数据库；已完成
消息默认保留 14 天并按每批 500 条清理，可使用 `CompletedRetentionDays`、
`MaintenanceIntervalSeconds` 和 `CleanupBatchSize` 调整。应用暴露
`Jiaowu.BackgroundJobs` Meter，其中包含发布量、处理量、发布耗时、处理耗时和清理量，
可由现有日志平台或运行时指标采集器汇总。MySQL 或 RabbitMQ 暂时不可用时，未完成
消息会根据 Outbox 状态和租约继续补投。迁移服务应先应用
`BackgroundJobOutbox` 数据库迁移，再启动应用实例。

### 运维与审计控制台

具备 `system.operations.view` 权限的账号可从“组织与权限 → 运维与审计”查看系统性能，
查询写操作与失败请求审计、全部后台任务类型、数据库、缓存与任务通道健康状态，并查看由
5xx、失败/重试任务、健康探针和备份时效汇总出的异常告警。修改 Swagger 开放状态、创建
备份和执行恢复演练还必须具备 `system.operations.manage`；前端按钮隐藏不替代后端授权。

审计事件默认保留 365 天，后台按每批 1000 条清理。可通过
`Operations__AuditRetentionDays`、`Operations__AuditCleanupIntervalHours` 和
`Operations__AuditCleanupBatchSize` 调整；启用 ClickHouse 分析时，MySQL 审计保留期
不得短于 ClickHouse 的源数据回看期。

SQLite 开发环境直接使用在线备份 API。MySQL 环境需要在服务器安装 `mysqldump` 与
`mysql`（容器镜像已包含对应的 `mariadb-dump` 与 `mariadb` 客户端），并配置独立的
`ConnectionStrings__OperationsMySql`。该账号不得复用日常业务账号：它需要读取业务库，
并只应被授权创建和删除名称为 `jiaowu_restore_drill_*` 的临时演练库。恢复演练不会覆盖
当前业务库，流程是“校验 SHA-256 → 恢复到随机临时库 → 检查表结构 → 删除临时库”。

备份目录必须是仅服务账号可写的持久化目录。示例配置使用
`/var/lib/jiaowu/backups`；Compose 已挂载独立命名卷。启用 MySQL TLS 时，还要通过
`Operations__MySqlAdditionalArguments__N` 传入与所选命令行客户端匹配的 CA 与主机名
校验参数。例如 Oracle MySQL 客户端使用 `--ssl-mode=VERIFY_IDENTITY` 和
`--ssl-ca=/etc/jiaowu/mysql-ca.pem`，容器内 MariaDB 客户端使用 `--ssl`、
`--ssl-ca=...` 与 `--ssl-verify-server-cert`。

## 跨平台发布与 Docker

### GitHub Actions

- `.github/workflows/rc-acceptance.yml` 在 master 推送、向 master 提交 PR 或手动运行时验收。同一引用的新运行会取消旧运行。Release 解决方案只编译一次，与 Web 和 Capacitor 并行。后端回归和 MySQL 从同一次运行下载测试程序集。浏览器任务合并 API 与 Web 产物，设置 `PLAYWRIGHT_PUBLISHED_API=true` 启动已发布的 API，使用独立 SQLite。常规本地 Playwright 仍使用项目的 Release 构建。
- MySQL 8.4 镜像按系统、架构和远端摘要缓存。摘要变化会重新拉取，无法解析摘要时直接拉取标签。只缓存镜像，不缓存数据库卷。容器仅绑定回环地址，临时库验证迁移、学费快照与排课约束等查询。Chromium 按系统、架构与 Playwright 版本缓存，命中后仍检查浏览器和系统依赖。
- NuGet 缓存按系统、架构、目标运行时和依赖配置区分，排除仅包含产品版本的 `versions.props` 和生成目录。平台包可回退到主机构建的依赖缓存。pnpm 依赖按 `web/pnpm-lock.yaml` 恢复。RC 摘要统计本次运行中返回结果的缓存恢复次数，只有精确命中计入分子，部分命中计入分母。镜像与浏览器准备耗时包括恢复和必要的安装操作，不含任务结束时的缓存上传。
- RC 汇总检查保留原名称 `MySQL, permission, browser and package acceptance`。构建及五项检查必须全部成功，后端或 MySQL 测试执行数为零也会失败。摘要包含各项状态、TRX 统计和可用产物链接。报告和发布目录最多保留 14 天，编译和 Web 中间产物保留 1 天。
- `.github/workflows/build-packages.yml` 和 `sign-packages.yml` 仅供发布入口调用。前者负责版本校验、前端构建、正式流程的后端测试和六平台打包，后者使用对应环境签名、验签。工具链和缓存配置位于 `.github/actions/`。
- `.github/workflows/publish.yml` 处理非 beta 的 `v` 前缀版本标签，程序包签名校验通过、GHCR 多架构镜像推送成功后才创建 GitHub Release。预发布标签会标记为 Prerelease。最终压缩包工作流产物保留 7 天。
- `.github/workflows/beta.yml` 处理 `v*-beta*` 标签，仅打包签名，最终产物保留 14 天。两个流程的中间产物只保留 1 天，过期后需重新运行完整流程。
- 标签必须使用不带构建元数据的 SemVer，例如 `v4.1.0`，去掉 `v` 后应与 `versions.props` 中后端、前端和 Swagger 版本一致。手动选择标签时沿用标签规则。手动选择分支时仅允许 master，生成 `0.0.0-dev.<运行号>` 或 `0.0.0-beta.<运行号>` 测试包，不创建 Release。手动运行 publish 仍会推送带 manual 和 SHA 标签的镜像。
- 签名任务分别引用 GitHub 的 `production` 和 `beta` 环境。请在仓库设置中限制允许部署的分支与标签，将 `PACKAGE_SIGNING_PRIVATE_KEY_BASE64` 放在对应环境的 Secrets 中，移除不再需要的仓库级副本。可在环境变量（Variables）中设置独立可信 PEM 公钥的 Base64 值 `PACKAGE_SIGNING_PUBLIC_KEY_BASE64`。未设置时会告警，仅用签名私钥导出的公钥检查一致性，不能验证发布者身份。

### Gitea Actions

`.gitea/workflows/publish.yml` 在推送 `v*` 标签或手动运行时执行，beta 标签由单独的
工作流处理。工作流生成以下依赖框架的程序包，目标服务器需要安装匹配版本的 ASP.NET Core Runtime：

| 操作系统 | CPU 架构 | RID | 压缩格式 |
| --- | --- | --- | --- |
| Windows | x64 | `win-x64` | `.zip` |
| Windows | ARM64 | `win-arm64` | `.zip` |
| Linux | x64 | `linux-x64` | `.tar.gz` |
| Linux | ARM64 | `linux-arm64` | `.tar.gz` |
| macOS | Intel | `osx-x64` | `.tar.gz` |
| macOS | Apple Silicon | `osx-arm64` | `.tar.gz` |

- `SHA256SUMS`：所有压缩包的 SHA-256 校验值
- `SHA256SUMS.sig`：对校验清单的 RSA-SHA256 数字签名，可验证清单由发布密钥签发

发布工作流要求在 Gitea 配置 `PACKAGE_SIGNING_PRIVATE_KEY_BASE64` Secret（将 PEM 私钥
Base64 编码后存入）。私钥应离线保管或仅供受控发布环境使用，不能提交到仓库。公钥必须
通过独立可信渠道分发并固定保存；不能直接信任与压缩包放在一起的公钥。下载后，在 Bash
环境或 Windows PowerShell 中运行（两个验证脚本都随发布产物提供）：

```powershell
.\Verify-PlatformPackages.ps1 -PackageDirectory <下载目录> -TrustedPublicKey <可信发布公钥.pem>
```

Linux/macOS 的 Bash 环境运行：

```bash
bash <下载目录>/verify-platform-packages.sh <下载目录> <可信发布公钥.pem>
```

脚本先验证 `SHA256SUMS.sig`，通过后再校验清单内所有压缩包的 SHA-256。任一步失败都应
停止安装或部署。公钥应由管理员通过已认证渠道发给用户，或预先安装在受信任设备上。

Windows 使用 `Jiaowu.Api.exe` 启动，Linux/macOS 使用 `./Jiaowu.Api`；
各压缩包都包含 `.env.example`。

工作流同时使用 Buildx 构建 `linux/amd64`、`linux/arm64` 镜像并推送至 Gitea
Container Registry：

```text
git.biss.click/biss/academic-affairs-system
```

仓库的 Actions 权限必须允许内置 `GITEA_TOKEN` 写入 Packages 和 Releases。版本标签
会创建 Gitea Release；手动运行只保留工作流产物并推送
`manual-<run-number>`、`sha-<commit>` 镜像标签。

Beta 构建使用 `.gitea/workflows/beta.yml`：推送 `v*-beta*` 标签（例如
`v4.1.0-beta.1`）或在 Gitea Actions 中手动运行。工作流构建前端并发布、打包后端，
不运行测试，也不构建 Docker 镜像；压缩包和校验文件作为工作流产物保存，不创建
Release。手动运行默认版本为 `0.0.0-beta.<run-number>`。

### 简单 Compose：连接外部 MySQL

已有独立 MySQL 8.4 时，使用
[`compose.app.example.yml`](compose.app.example.yml)。该文件只有一个 `app` 服务，
不会创建 MySQL 容器或数据库卷。先将 `.env.example` 复制为 `.env`，填写外部数据库、
JWT、域名和跨域配置：

```powershell
Copy-Item -LiteralPath '.env.example' -Destination '.env'
```

`.env` 中的 MySQL 主机必须是**容器可以访问的地址**，不能把宿主机数据库写成
`localhost`。Docker Desktop 可按实际环境使用 `host.docker.internal`；远程数据库应
填写其 DNS 名称。使用私有 CA 时，把证书放到 `certs/mysql-ca.pem`，并取消 Compose
文件底部的只读挂载配置注释。

本地构建、迁移和启动：

```powershell
$composeFile = 'compose.app.example.yml'

$buildArgs = @('--file', $composeFile, 'build', 'app')
& docker compose @buildArgs
if ($LASTEXITCODE -ne 0) { throw 'Docker 镜像构建失败。' }

$migrateArgs = @('--file', $composeFile, 'run', '--rm', 'app', '--migrate-only')
& docker compose @migrateArgs
if ($LASTEXITCODE -ne 0) { throw '数据库迁移失败。' }

$upArgs = @('--file', $composeFile, 'up', '--detach', 'app')
& docker compose @upArgs
if ($LASTEXITCODE -ne 0) { throw '应用启动失败。' }
```

Linux/macOS 使用相同的 Compose 文件：

```bash
cp .env.example .env
docker compose -f compose.app.example.yml build app
docker compose -f compose.app.example.yml run --rm app --migrate-only
docker compose -f compose.app.example.yml up -d app
```

如使用 Gitea 已发布镜像，可在 `.env` 末尾添加
`JIAOWU_IMAGE=git.biss.click/biss/academic-affairs-system:<镜像版本>`，将占位符替换为实际发布的镜像标签，然后跳过 `build`。
宿主机端口可通过 `JIAOWU_PORT` 调整，默认是 8080。

只有连接到专用空演示数据库时，才执行：

```powershell
$demoArgs = @(
    '--file', 'compose.app.example.yml'
    'run', '--rm', 'app'
    '--seed-demo-data', '--confirm-production-demo-data'
)
& docker compose @demoArgs
if ($LASTEXITCODE -ne 0) { throw '演示数据写入失败。' }
```

该命令不会启动长期运行的 Web 容器。演示数据写入成功后删除 `.env` 中临时使用的
`SeedAdmin__*` 配置，再执行正常的 `up --detach app`。

### 一体化 Compose：MySQL 8.4 演示环境

仓库提供跨 Windows、Linux 和 macOS Docker Desktop 使用的
[`compose.example.yml`](compose.example.yml)。它包含 MySQL 8.4、一次性数据库迁移、
Web 服务和一个默认关闭的演示数据工具服务。数据库数据保存在命名卷中，MySQL 端口不
暴露到宿主机；容器日志默认轮转为 3 个 10 MB 文件。

先复制并编辑配置。PowerShell：

```powershell
Copy-Item -LiteralPath '.env.docker.example' -Destination '.env.docker'
```

Linux/macOS：

```bash
cp .env.docker.example .env.docker
```

把 `.env.docker` 中所有密码和 JWT 空值填成独立随机值；`JWT_KEY` 至少使用 64 个
随机十六进制字符。该文件已被
`.gitignore` 排除，不要提交；Compose 通过 `--env-file` 在运行时插值并把应用需要的
配置传入容器，镜像构建过程不需要也不会得到这些值。

如需在当前机器构建镜像，保留 `JIAOWU_IMAGE=jiaowu:local` 并执行：

```powershell
$composeArgs = @(
    '--file', 'compose.example.yml'
    '--env-file', '.env.docker'
    'build', 'app'
)
& docker compose @composeArgs
if ($LASTEXITCODE -ne 0) { throw 'Docker 镜像构建失败。' }
```

也可以把 `JIAOWU_IMAGE` 改成工作流发布的镜像地址和明确版本标签。正常启动不会写入演示数据：

```powershell
$composeArgs = @(
    '--file', 'compose.example.yml'
    '--env-file', '.env.docker'
    'up', '--detach', 'app'
)
& docker compose @composeArgs
if ($LASTEXITCODE -ne 0) { throw 'Compose 启动失败。' }
```

Compose 会先等待 MySQL 健康，再执行 `migrate`；只有迁移成功才启动 `app`。首次需要
演示数据时，应在**尚未启动 app 的全新空库**上单独执行：

```powershell
$composeArgs = @(
    '--file', 'compose.example.yml'
    '--env-file', '.env.docker'
    'run', '--rm', 'demo-data'
)
& docker compose @composeArgs
if ($LASTEXITCODE -ne 0) { throw '演示数据写入失败。' }
```

`demo-data` 使用 `tools` profile，因此普通 `docker compose up` 不会执行它；显式指定
该服务时 Compose 会自动启用其 profile，并启动 MySQL、执行迁移后再写入数据。应用自身
还会强制检查确认参数和空业务库，检测到已有业务数据会拒绝写入。成功后，从
`.env.docker` 删除三个 `SEED_ADMIN_*` 配置，再启动 `app`。

Linux/macOS 的 Compose 参数完全相同，可直接运行：

```bash
docker compose -f compose.example.yml --env-file .env.docker build app
docker compose -f compose.example.yml --env-file .env.docker run --rm demo-data
docker compose -f compose.example.yml --env-file .env.docker up -d app
docker compose -f compose.example.yml --env-file .env.docker logs --follow app
```

示例中应用与 MySQL 位于 Compose 私有网络，所以内部连接使用
`SslMode=Disabled`，MySQL 未映射宿主机端口。这适合独立演示环境；正式生产连接外部
MySQL 时仍应使用前文的 `SslMode=VerifyFull` 和 CA，并拆分具备 DDL 权限的迁移账号与
仅具备业务 DML 权限的应用账号。官方 MySQL 镜像通过 `MYSQL_USER` 创建的账号会获得
示例数据库的全部权限，因此这个一体化 Compose 不能替代生产环境的最小权限设计。

Docker 镜像不包含 `.env`、数据库密码或 JWT 密钥。应用容器以非 root 用户运行并监听
8080 端口；生产环境仍应由反向代理负责 HTTPS、访问日志和请求大小限制。

## 验证与质量检查

提交前可按与发布工作流一致的顺序执行以下检查。`pnpm install --frozen-lockfile` 使用锁定依赖；后端测试使用 Release 配置。

```powershell
Set-Location web
pnpm install --frozen-lockfile
pnpm run build
pnpm audit --audit-level=moderate

Set-Location ..
dotnet test Jiaowu.slnx --configuration Release
git diff --check
```

候选版本可以运行一键 RC 验收。脚本会保留 Markdown/JSON 报告和发布产物；传入具备建库、迁移和删库权限的 MySQL 8.4 测试连接后，会创建名称受限为 `jiaowu_acceptance_*` 的一次性数据库，执行全部生产迁移、核心查询和二次迁移幂等检查，完成后只删除该临时库。

```powershell
./scripts/rc-acceptance.ps1 `
  -MySqlConnectionString 'Server=127.0.0.1;Port=3306;User=root;Password=***;SslMode=Disabled;'
```

未传 MySQL 连接或使用 `-SkipBrowser` 时，报告结果为 `PARTIAL`，不能作为生产放行依据。Gitea 的 `RC production acceptance` 工作流会在 MySQL 8.4 服务上强制执行真实迁移/查询验收，同时运行关键接口服务端权限矩阵、Chromium 公共页面与鉴权跳转冒烟、Web/Capacitor 构建、依赖审计和发布打包，并将证据作为工作流产物保留。构建和自动化验收仍不等同于生产部署后的 HTTPS、反向代理、外部身份源与真实业务数据验收。

## 归档策略

人员和课程列表默认显示未归档记录，可切换“已归档”或清空筛选查看全部；成绩管理提供同样的归档筛选。学期管理保留当前和历史学期展示，并可按归档状态筛选。各页面均提供单条、批量归档及恢复，提交前展示阻断事项和处理入口，归档或恢复原因必填，每批最多 100 条。批量请求逐项重新校验和提交，显示每条记录的处理结果。

- 人员：学生毕业／退学、教师退休／离职后可归档；归档前检查相关未结课任务、未发布成绩、学生待审批事项和必办离校事项。恢复不会变更学籍、任职状态或登录账号状态。
- 课程：未结束教学任务，以及在读学生适用的已发布培养方案会阻止归档。已归档课程退出新开课和课程申报选项；已有培养方案、教学任务和成绩引用保留。课程启停状态独立于归档状态。
- 学期：当前学期不可归档；开放选课批次、未结束教学任务、未建册或未发布成绩需要先处理。恢复后仍为历史学期，不会自动设为当前。归档不会连带归档人员、课程，也不冻结补考和成绩更正。
- 成绩：以教学班成绩单为单位，仅允许已发布且没有待审批成绩更正的成绩单归档。归档标记独立于发布状态，成绩单、绩点、毕业审核和历史统计继续使用原正式成绩；更正仍走既有审批流程。

已归档人员、课程和学期不能直接编辑或删除；人员、课程和学期 Excel 导入不能覆盖已归档记录，导出遵循列表归档筛选。教学任务发布和撤销结课会检查已归档的学期、课程与教师。归档操作按原有角色及学院范围授权，课程继续执行公共课校级维护规则，学期由校级管理员管理。每次状态变化保留操作者、时间和原因，恢复不删除历史日志。

统一接口为 `POST /api/archives/{kind}/preview`、`POST /api/archives/{kind}/apply` 和 `GET /api/archives/{kind}/{id}/history?page=1`，其中 `kind` 为 `teachers`、`students`、`courses`、`terms`、`grades`。原学期归档接口继续可用并复用同一校验流程。历史日志按每页 20 条读取，旧归档记录不会伪造操作日志。

数据库新增 `20260905093721_UnifiedArchiving` MySQL 迁移；SQLite 开发库由 `DevelopmentSqliteMigrator` 补齐字段和归档日志表，已有记录默认未归档，已有学期归档状态保留。部署时应按现有数据库升级流程应用迁移。

## 许可证

本项目采用 [GNU General Public License v3.0](LICENSE)（GPL-3.0）发布。使用、修改或再分发本项目时，请遵守该许可证的条款。
