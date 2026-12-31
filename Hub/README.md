# MiHomeHub 0.3.0 测试版 · Android 与 NAS

Android 和 NAS 使用与 Windows、macOS 相同的 Avalonia 主窗口、页面、视图模型和设备服务。Android 在手机本地运行，NAS 在容器里运行，浏览器负责显示窗口和传递输入。两端各自保存账号、设置和本地任务。

**从 0.2.0 升级前，请先备份。** 旧版独立面板的登录信息、定时和联动不会自动迁入桌面版的数据目录。请先记下原有规则，停止旧实例，再在新版本扫码登录、核对设备和任务。避免在多个主机上重复启用同一条本地规则。

## 首次使用

1. 安装下面的 Android 包或启动 NAS 容器。NAS 要先输入访问密钥，之后两端的登录步骤相同。
2. 在登录窗口用米家 App 扫码并确认。若已关闭窗口，可点主窗口上方的「登录」重新打开。未登录时可查看界面，不能据此判断真实设备的接入状态。
3. 登录后核对当前家庭和房间。从「首页」查看看板，点设备卡打开详情，从「智能」进入场景、自动化、定时和本地联动。第三方入口是否显示与桌面版的开发模式设置一致。
4. 使用键盘时，按 `2` 打开全屋设备，按 `3` 进入智能，按 `Esc` 关闭当前弹窗。输入文字时，数字键用于输入。自定义组合键只在窗口获得焦点并收到按键时生效，浏览器和系统可能优先处理部分按键。

没有传感器时，部分看板卡片会沿用桌面版的示例读数。设备控制取决于登录授权、机型、设备规格和网络。局域网设备需能从实际运行 MiHomeHub 的主机访问。

## 在 Android 上运行

使用 Android 8.0 及以上的 ARM64 设备，安装 `MiHomeHub-0.3.0-arm64.apk` 即可独立使用。要访问 NAS，请用浏览器打开下文的 NAS 地址。

- 保留桌面布局，横屏更易操作。双指缩放、平移，单指上下滑动列表，横向拖动滑块。长按后松开相当于右键，拖动卡片时先按住再移动。
- Android 返回键对应窗口的 `Esc`。软键盘展开时，系统可能先收起键盘。
- 凭据由 Android Keystore 保护，数据保存在应用私有目录。卸载或清除应用数据前请保留所需配置。只有签名相同的 APK 才能覆盖安装。
- 登录并启用本地定时或联动后，应用会尝试用前台服务保持同一个调度器运行。系统休眠、强制停止和厂商省电限制都可能影响执行。重启手机后请重新打开应用并确认任务状态。

## 在 Linux NAS 上运行

准备 Docker 和 Compose v2。按 NAS 的处理器选择 `MiHomeHub-0.3.0-NAS-amd64.zip`（Intel / AMD x86_64）或 `MiHomeHub-0.3.0-NAS-arm64.zip`（ARM64 / aarch64）。完整解压后，在含有 `start.sh` 和 `compose.yaml` 的目录执行以下命令。

```sh
sh start.sh
```

脚本校验离线镜像、导入本机并启动服务。第一次运行会生成隐藏文件 `.env`，以后复用它和同一个数据卷。若原来已部署，请先备份并保留原来的 `.env`。

1. 在可信局域网内打开脚本输出的 `https://NAS内网IP:8788/`。使用自签名证书时，将浏览器证书详情中的 SHA-256 指纹与 NAS 终端的 `Web TLS SHA-256` 核对。无法核对或不一致时不要输入访问密钥。
2. 在 NAS 上查看 `.env`，只把 `HUB_ACCESS_KEY=` 后面的值填入网页。请勿把密钥放入链接、截图或聊天。页面刷新后需重新输入。
3. **所有连接共享同一个窗口和同一个米家会话。** 持有访问密钥的人可以看到当前页面并进行控制。关闭标签页不会退出账号，也不会停止本地定时。若选择「仅本次生效」，本次会话持续到退出登录或主机进程结束。

### 网络与维护

Compose 使用宿主网络。默认 HTTPS 监听私有 IPv4 和回环地址。仅允许可信设备访问，不要把控制端口映射到公网。修改 `.env` 后重新执行 `sh start.sh`。

| 配置项 | 默认值与用途 |
| --- | --- |
| `HUB_WEB_PORT` | `8788`，设为 `0` 可关闭直连 HTTPS |
| `HUB_WEB_IP` | 留空时监听所有活动的私有 IPv4，可填写单个本机内网地址 |
| `HUB_PORT` | `8787`，仅供 NAS 本机健康检查或反向代理 |
| `TZ` | `Asia/Shanghai`，按定时任务使用的时区设置 |

使用反向代理时，配置可信 HTTPS 证书，将站点根目录和 `/api/` 一起转发至 `http://127.0.0.1:8787/`，保留 `Authorization` 请求头。维护命令在部署目录执行。

```sh
docker compose -p mihomehub ps
docker compose -p mihomehub logs --tail 60 mihomehub
curl -fsS http://127.0.0.1:8787/healthz
```

备份时先执行 `docker compose -p mihomehub stop`，保存 `.env` 和整个 `mihomehub_climate` 卷，随后执行 `docker compose -p mihomehub start`。卷挂载到容器的 `/home/app`，其中 `.mihomehub/desktop/` 保存桌面配置与数据。请一并保管 `storage.key`、`web.pfx` 及旧版文件。丢失存储密钥会导致受保护的数据无法读取，轮换网页访问密钥无法恢复它。不要使用会删除卷的 `down -v`。

## 仍有的平台差异

- 系统托盘、桌面组件、开机启动、桌面安装器和系统级全局热键依赖 Windows 或 macOS。Android 与浏览器只处理应用内输入。
- 摄像头实时画面、监控大屏和相关音视频功能依赖桌面取流与解码组件。麦克风、内嵌 3D 视图、系统文件选择器等原生集成也未完全接入。窗口中能看到某个入口，不代表对应的系统组件可用。
- 各主机使用独立的数据目录。NAS 上的文件路径指向容器，浏览器无法直接访问客户端的本地文件。

## 从源码构建与检查

在仓库根目录使用 .NET 10 SDK。Android 构建还需要 .NET Android 工作负载、JDK 17 和 Android SDK 36.1。桌面项目和 `Hub/MiHomeHub.slnx` 分开构建。后续公共功能应在原有页面和业务代码中修改，平台项目只负责宿主适配。

```sh
dotnet build Hub/MiHomeHub.Server -c Release
dotnet build Hub/MiHomeHub.Android -c Release -r android-arm64
dotnet test tests/MiHomeHub.Tests/MiHomeHub.Tests.csproj -c Release
```

从源码在本机创建 NAS 镜像并启动时，使用仓库根目录作为构建上下文。

```sh
docker build -t mihomehub:0.3.0 -f Hub/Dockerfile .
sh Hub/start.sh
```

构建 Server 后，可在能加载 `playwright-core` 的 Node.js 环境运行 `node Hub/tests/desktop.cjs`。默认使用 Windows 上的 Edge，其他安装位置用 `EDGE_PATH` 指定。测试使用临时目录和回环 HTTPS，检查访问密钥、窗口操作、触屏拖动及设置保存，不需要登录真实账号。

许可证与第三方声明见 `LICENSE`、`NOTICE`、`THIRD-PARTY-NOTICES.md` 和字体目录中的 `OFL.txt`。
