# Shyd.Prism

仿 Prism 的**精简 AOT 兼容** Avalonia 应用框架。把 Prism 最核心的使用体验（DialogService、区域导航、MVVM 基座）用**显式泛型注册 + 闭包工厂**重新实现——全程无反射、无程序集扫描、无字符串查类型，`PublishAot=true` + `TrimMode=full` 下零 trim 警告。

> 为什么不用 Prism 本体？Prism 依赖运行时反射，与 NativeAOT/裁剪不兼容。本项目保留它的 API 思想，牺牲动态能力换取 AOT 安全。

## 依赖与兼容性

两个包都以**最低可用版本**声明依赖（NuGet 版本号即下界，宿主已引用更高版本时自动统一、不强制降级），并同时提供 `net8.0` / `net10.0` 目标资源（net8.0 / net9.0 项目取 net8.0 资源，net10.0+ 项目取 net10.0 资源）：

| 包 | 依赖 | 说明 |
|---|---|---|
| `Shyd.Prism.Core` | `CommunityToolkit.Mvvm >= 8.0.0` | 唯一依赖（net6.0+ 目标组无传递依赖）。`ViewModelBase` 继承 `ObservableObject`，[ObservableProperty] 等源生成器才能为派生的 ViewModel 生成属性；源生成器/分析器不会经 NuGet 传递，需要使用 `[ObservableProperty]`、`WeakReferenceMessenger` 时请在宿主项目直接引用 `CommunityToolkit.Mvvm` |
| `Shyd.Prism.Avalonia` | `Shyd.Prism.Core`、`Avalonia >= 11.1.0`、`Microsoft.Extensions.DependencyInjection.Abstractions >= 8.0.0` | 只依赖 DI **抽象**（`IServiceCollection` / `IServiceProvider`），不绑定 DI 实现与版本：宿主自行引用 `Microsoft.Extensions.DependencyInjection`（或其它实现）即可，支持 11.x 全系 Avalonia |

## 项目结构

| 项目 | 内容 | 命名空间 |
|---|---|---|
| `src/Shyd.Prism.Core` | 无 UI 依赖：MVVM 基类、键值参数、i18n 机制（内容由宿主注入） | `Shyd.Prism.Mvvm` / `Parameters` / `Localization` |
| `src/Shyd.Prism.Avalonia` | DialogService（内容/窗口弹窗）、区域导航（Region/RegionManager）、`{loc:Tr}` 标记扩展、Toast 通知 | `Shyd.Prism.Dialogs` / `Regions` / `Notifications` / `Localization` |
| `tests/Shyd.Prism.Tests` | 框架单元测试（43 个） | `Shyd.Prism.Tests.*` |

## 快速上手

### 1. 安装

```xml
<!-- 引用 NuGet 包（本地源见 pack-local.ps1，或发布到 nuget.org 后直接用；两个包版本号统一） -->
<PackageReference Include="Shyd.Prism.Core" Version="1.3.0" />
<PackageReference Include="Shyd.Prism.Avalonia" Version="1.3.0" />

<!-- 宿主自行提供 DI 实现与 MVVM 工具包（源生成器需要直接引用才会生效） -->
<PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="8.0.0" />
<PackageReference Include="CommunityToolkit.Mvvm" Version="8.4.2" />
```

### 2. 注册弹窗 / 页面（显式泛型，无反射）

```csharp
// Program.cs / ServiceCollection
services.AddDialog<MyDialogView, MyDialogViewModel>("myDialog");  // UserControl 内容弹窗（放入 DialogWindow 宿主）
services.AddPageForNavigation<MainView, MainViewModel>("Main");   // 区域导航页面
```

### 3. 弹窗 ViewModel 实现 IDialogAware

```csharp
public sealed partial class MyDialogViewModel : ViewModelBase, IDialogAware
{
    public string Title => "标题";
    public event Action<IDialogResult>? RequestClose;

    public bool CanCloseDialog() => true;
    public void OnDialogOpened(IDialogParameters parameters)
    {
        // parameters.TryGetValue<string>("key", out var value);
    }
    public void OnDialogClosed() { }
}
```

```csharp
// 打开：异步等待结果（内部自动封送 UI 线程、支持超时/宿主配置/复用激活）
var result = await dialogs.ShowDialogAsync("myDialog", new DialogParameters { ["key"] = value });
// 也可以按 ViewModel 类型查找（泛型，编译期安全）
var result = await dialogs.ShowDialogAsync<MyDialogViewModel>();
```

### 4. 页面 ViewModel 实现 INavigationAware + 区域声明

```xml
<!-- MainWindow.axaml -->
<ContentControl nav:Region.RegionName="MainRegion" />
```

```csharp
public sealed partial class HistoryViewModel : ViewModelBase, INavigationAware { ... }

// 导航 / 返回（导航日志）
regionManager.RequestNavigate("MainRegion", "History");
regionManager.GoBack("MainRegion");
```

### 5. i18n（源语言由使用者声明，内容归宿主）

框架只提供机制（JSON 语言包扫描、种子不覆盖用户文件、缺失 key 合并、热重载），**源语言与翻译内容由你的应用声明**：

```csharp
// 英文开发者：声明源语言为 en-US，代码里直接写 loc:Tr 'send file'（key 即源语言文本）
// 中文开发者：声明 SourceLanguage("zh-CN", "简体中文")，写 loc:Tr '发送文件'
Loc.Initialize(dataDirectory, MyAppLanguagePacks.BuiltIn,
    new SourceLanguage("en-US", "English (US)"));
```

```xml
<TextBlock Text="{loc:Tr 'send file'}" />  <!-- xmlns:loc="using:Shyd.Prism.Localization" -->
```

未翻译的 key 原样返回源语言原文；未注册语言回退到声明的源语言。

### 6. 消息总线

框架不内置事件聚合器：宿主直接引用 `CommunityToolkit.Mvvm`，使用其 `WeakReferenceMessenger`（AOT 安全、弱引用防泄漏）：

```csharp
WeakReferenceMessenger.Default.Register<MyMessage>(this, (recipient, message) => Handle(message));
WeakReferenceMessenger.Default.Send(new MyMessage());
```

### 7. 自定义 Toast 外观

框架内置卡片是自包含样式；想让通知卡片符合你的主题，继承 `ToastWindowBase` 设计外观——
内容注入（绑定 `ToastTitle` / `ToastMessage` / `ToastHint`）与点击行为（点卡片 → OnClick → 延迟关窗）全部由基类负责，子类零逻辑：

```xml
<!-- MyToastWindow.axaml：x:DataType="prism:ToastWindowBase"，绑定规定的内容字段 -->
<TextBlock Text="{Binding ToastTitle}" />
<TextBlock Text="{Binding ToastMessage}" />
<TextBlock Text="{Binding ToastHint}" IsVisible="{Binding HasHint}" />
```

```csharp
public partial class MyToastWindow : ToastWindowBase
{
    public MyToastWindow() { InitializeComponent(); }
}

// 注册
services.AddSingleton<IToastService>(_ => new ToastService(ownerProvider, () => new MyToastWindow()));
```

## AOT 说明

两个包均标注 `IsAotCompatible=true`。发布 AOT 应用时使用 `dotnet publish -c Release -r <rid> -p:PublishAot=true`，本框架不产生任何 trim 警告（不使用 Activator.CreateInstance / Type.GetType / 程序集扫描；依赖注入经 `IServiceCollection` 显式注册，框架只依赖 `Microsoft.Extensions.DependencyInjection.Abstractions`，DI 实现由宿主提供）。

## 版本升级（框架开发者）

```powershell
# 1) 改根目录 Directory.Build.props 里的 <Version>（Shyd.Prism.Core 与 Shyd.Prism.Avalonia 共用同一版本号）
# 2) 打包到本地文件夹源
.\pack-local.ps1            # 默认输出 D:\StudyNode\nuget-local
# 3) 消费项目把 PackageReference 的 Version bump 到新版本后 restore
```

## License

MIT
