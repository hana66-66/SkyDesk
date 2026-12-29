# 桌上浮游城 · SkyDesk

一款在 Windows 桌面上行走的非官方坎公桌宠。把小人拎到窗口上方松开，它会落在窗沿上。右键打开旅馆，可以换角色、试穿超级时装，也可以翻台词册听配音。

**[下载 Windows x64 版](https://github.com/hana66-66/SkyDesk/releases/download/v0.4.6/SkyDesk-v0.4.6-win-x64.zip)** · [版本说明与校验值](https://github.com/hana66-66/SkyDesk/releases/tag/v0.4.6) · [Unity 动作预览](outputs/SkyDeskUnity/README.md)

> **需要自备有权使用的角色素材。** 仓库和程序包不含游戏骨骼、贴图、录音或完整图鉴。没有基础素材时，程序会提示缺少文件并退出。包内附有 150 位角色的清单模板、造型索引和少量手译字幕。

## 0.4.6 更新

- 在旅馆「原地待机」旁或托盘皇冠的右键菜单里勾选「开机自启」，下次登录 Windows 时只显示上次的桌宠。旅馆保持收起，也不会播放选角语音。
- 修正喷射粒子、飘落的树叶和配饰引起的角色跳位，调整部分造型坐下、投喂和打盹时的落点。旅馆按造型固定预览比例，靠近屏幕边缘时会给动作留出空间。Unity 调试预览也同步修正了位置和缩放。
- 从旧版升级时，先在旅馆点「退出程序」，再将压缩包内「桌上浮游城」文件夹中的内容覆盖到原程序目录。保留自己的素材、语音和图鉴文件夹。收藏与偏好设置会自动沿用。

## 第一次运行

1. 在 Windows 10 或 11 x64 上完整解压发布包。桌宠使用 .NET Framework 4.8，无需启动 Unity。
2. 把自己的 `角色素材` 文件夹放在 `桌上浮游城.exe` 旁边。如果已有 `manifest.json`，保留原清单。若只有素材文件，复制 [manifest.example.json](docs/manifest.example.json) 到 `角色素材` 目录，改名为 `manifest.json`，只保留自己拥有完整文件的角色条目。
3. 可选用 PowerShell 运行 `检查素材.ps1`，核对程序、清单、图集、侧面骨骼和语音大小。检查脚本不会启动桌宠，也不会下载文件。
4. 双击 `桌上浮游城.exe`。收起旅馆后，右键小人或点击托盘皇冠可再次打开。点击「退出程序」可完全关闭。

「开机自启」默认关闭。勾选后，程序会在当前用户的 Windows 登录启动项中登记带有 `--tray` 参数的程序路径。取消勾选即可移除。若移动了程序目录，请在新位置重新勾选。手动双击程序仍会打开旅馆。

以小公主为例，基础文件可以这样放。清单中的 `assetName` 对应图集文件名，贴图名以图集内的记录为准。程序会递归查找基础图集。缺少正面或背面骨骼时会使用侧面。

```text
桌上浮游城/
├── 桌上浮游城.exe
├── spine-csharp.dll
├── SkyVoice.dll
├── 检查素材.ps1
├── 角色素材/
│   ├── manifest.json
│   ├── 其他_小公主/princess_小公主/
│   │   ├── princess.atlas
│   │   ├── princess__page0.png
│   │   ├── princess_side.bytes
│   │   ├── princess_front.bytes
│   │   └── princess_back.bytes
│   └── 造型与时装/                     可选，保留原目录结构
├── gtwiki/data/                       可选，英雄图鉴与台词
├── 角色语音/                          可选，保留清单与录音相对路径
│   └── voices-manifest.json
└── 资源库/                            独立的在线浏览客户端
```

## 互动与配音

| 操作 | 效果 |
| --- | --- |
| 单击 | 触发角色的触碰回应 |
| 快速连点三下 | 思考一次，保持最后姿势 1.5 秒后回到待机 |
| 按住左键拖动，松开 | 落在露出的窗沿或任务栏上 |
| 鼠标指向小人，按 Ctrl 滚动滚轮 | 切换五档大小 |
| 旅馆 → 超级时装 → ★ 衣柜 | 查看当前角色可用的造型和专属台词 |
| 旅馆 → 敬礼 | 敬礼一次，保持姿势 1.5 秒后回到待机，期间配饰继续运动 |
| 托盘皇冠右键 → 恢复鼠标交互 | 关闭鼠标穿透 |

**切换配音语言**时，在旅馆左下角点击「角色语音」旁的「自动」，选择中文、日语或英语。「自动」依次查找同一句的中文、日语和英语录音。固定语种缺音时仅显示中文字幕。小公主的配音请选择「英语」或「自动」。

<img src="docs/voice-language.png" width="475" alt="旅馆左下角的角色语音开关、配音语言菜单和音量滑块">

动作速度为原速的 0.7 倍。字幕跟随角色的位置，避免随骨骼起伏而抖动。配音保持原速，长句会延长字幕显示时间。点击台词册中带 ▶ 的条目即可试听。详见[本地台词与录音说明](docs/本地台词说明.md)。

桌宠可以离线使用。打开「坎公资源库」需要联网和 Edge WebView2。收藏、位置、音量等设置保存在 `%LOCALAPPDATA%\SkyDeskDemo\spine-v2.ini`。

## 从源码构建

在仓库根目录使用 Windows PowerShell 执行以下命令。前两项无需游戏素材。

```powershell
.\work\native\build.ps1
.\work\talkresearch\test-lines.ps1
.\work\library\build.ps1
```

- Windows 桌宠使用系统的 .NET Framework 4.8 C# 编译器，输出到 `work/native/bin`。把该目录的文件和 [gtlibrary 声明](outputs/SkyDeskUnity/NOTICE.txt) 一起放入本地 `outputs/桌上浮游城`，按上面的结构添加素材。桌宠与 Unity 预览可共用此目录。
- 可选的资源库客户端构建脚本会下载并校验 WebView2 SDK，产物位于 `work/library/release`，可复制到程序旁的 `资源库` 文件夹。
- 用 Unity Hub 打开 `outputs/SkyDeskUnity`，测试版本为 6000.7.1f1。加载 `Assets/Scenes/SkyDesk.unity` 后按 Play 调试动作。
- `work/voicecodec` 提供语音解码器源码及 x64 DLL。可使用 Zig 0.13.0 执行 `.\work\voicecodec\build.ps1 -Zig <zig.exe路径>` 重建，随后将 DLL 和声明同步到 Unity 的 `Assets/Plugins/x86_64`。
- 如需更新衣柜索引，准备好 `角色素材/造型与时装/skins-manifest.json` 和 `gtwiki/data`，用 Python 3.9 或更高版本运行 `work/native/catalog03.py`，然后重新构建。
- `work/native/placement.tsv` 按骨骼和皮肤记录动作所需的左右半宽、落点上方高度、下方深度，以及个别动作的纵向偏移。单位为原始像素。没有测量数据的造型使用完整画布。

### 验证

有完整本地测试素材时，运行 `.\work\tests2\check.ps1` 可检查 150 位角色、衣柜、敬礼和思考的停留时间、字幕位置、PNG 序列帧和窗沿交互。运行 `.\work\voicetest\check.ps1` 可检查本地录音的校验值、解码与语言回退。测试依赖特定角色和造型，精简的素材目录不能通过全量测试。

## 来源与许可

- 角色和录音的权利归相应权利人。项目与游戏官方无关联。请仅使用有权使用的本地文件。
- 搜索索引和资源库链接参考 [crystal203 的 gtlibrary](https://github.com/crystal203/crystal203.github.io/tree/master/gtlibrary)，保留其[原始许可声明](outputs/SkyDeskUnity/NOTICE.txt)。
- [Spine C# 3.8](https://github.com/EsotericSoftware/spine-runtimes/tree/3.8/spine-csharp) 使用独立的 [Spine Runtimes 许可](outputs/SkyDeskUnity/Assets/Spine38/LICENSE.txt)。请遵守源码版权头及相应的 Spine Editor 授权要求。
- [SkyVoice 第三方声明](work/voicecodec/SkyVoice-NOTICE.txt) 涵盖 miniaudio 和 stb_vorbis。WebView2 条款随客户端一同分发。上述许可仅适用于相应组件。
