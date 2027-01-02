# 多语言资源

页面、共享组件和消息提示使用英文语义键。业务配置保留稳定的编号或枚举，渲染时通过键查找显示名称。需要在文案中放入名称、计数或时间时，把参数交给翻译函数，让各语言决定顺序和标点。

- Web 和 Capacitor 共用 `messages/<locale>/` 中的翻译。在对应业务模块添加键，按模块维护各语言。Vue 在渲染时使用 `t(key, args)`，普通 TypeScript 模块使用 `translate(key, args)`。用 `getDisplayLocale()` 或 `useI18n().locale` 格式化数字和日期。
- API 使用 `src/Jiaowu.Api/Resources/Infrastructure/Localization/Modules/<Module>.resx` 和 `<Module>.en-US.resx`。中文是默认资源。键采用 `Domain.Topic.Message`，值使用 .NET 的编号占位符。API 通过请求语言读取文案，用户提交的名称、备注和历史内容按原值展示。
- Android 桌面组件在 `web/native/android/app/src/main/res/values*/strings.xml` 中维护，Java 和 XML 引用资源 ID。iOS 权限说明在 `web/native/ios/*.lproj/InfoPlist.strings` 中维护，由原生配置脚本注册到 Xcode 项目。
- 导入文件的列名和可接受的单元格值属于数据协议。导入错误可以翻译，提示应保留上传文件实际接受的值。

## 跨模块验证

在根目录运行 `pnpm --dir web i18n:check` 核对键和参数，运行 `node web/scripts/i18n-progress.mjs` 扫描模块页面。另行检查组件、通知、接口和导出。例如，切换语言时应保留选课试排，换课通知应按收件人语言显示，需求分析工作表及列头应使用请求语言。教师姓名、课程名称和异常处理意见保留原文。

## 新增语言

1. 复制完整的 Web 资源目录和入口，使用 BCP 47 语言标签命名。在 `index.ts` 的 `localeSettings` 中添加资源、语言菜单标签和 Element Plus 语言包。
2. 为 API 添加相同语言的 `Modules/<Module>.<locale>.resx`，核对 `ModuleResourceCatalog` 的资源加载，并在 `AppCultures.Supported` 中注册。保持键和格式参数一致。
3. 添加对应的 Android `values-…` 和 iOS `.lproj` 资源。Android 需要按语言定义复数形式。
4. 在 `web` 运行 `pnpm run i18n:check`，在仓库根目录运行 `dotnet test Jiaowu.slnx`。再用目标语言验证页面、API 错误，以及涉及该语言的下载或原生界面。
