# AD跳汽水助手（win+android版）

> Windows 电脑 + 安卓手机：数据线连上，自动点「免费听」→ 看完广告 → 领免费听时长，一轮一轮自动跑。

一个双击就能用的 .NET Framework 4.8 WinForms 小工具（C# 单文件源码，系统自带 `csc.exe` 直接编译，不用装 SDK）。

---

## 功能

- **手机画面内嵌在窗口里**：基于 scrcpy，硬件解码 720p/30fps，`SetParent` 内嵌，不另开窗口；在画面上点一下就等于点手机，拖动等于滑动，可以直接扫码登录汽水音乐
- **自动进广告**：找「免费听 / 立即解锁 / 右上角免字」；都读不到时按实测坐标兜底点一次
- **只认右上角「领取成功」**：广告播放过程中不乱点，等右上角出现「领取成功」→ 点它 → 点弹窗里的「领取奖励」→ 自动进入下一轮广告
- **广告中途的弹窗自动点掉**：一支广告会多次弹「继续观看」，靠**绿色药丸像素判据**识别（自绘界面读不到控件文字），每次出现都点
- **掉进直播间自动退出**：识别直播间页 → 点右上角「×」（两次，第一次关半屏主页卡片）→ 还在就按返回键
- **跳出外部页面自动回来**：跑到应用商店/浏览器/系统设置/桌面时按返回键拉回汽水音乐
- **会员促销弹窗**：底部「元开通/续费」半屏弹窗，点上方遮罩关掉
- **挂机时停投屏（更快）**：投屏持续传帧会抢 USB 带宽，挂机时自动停掉、结束自动恢复，单帧截图从 ~1.9s 降到 ~1.1s
- **音量调到 1**：不清零也能听见一点，不吵；用 `input keyevent 24/25` 逐级逼近（`cmd media_session volume` 在 HarmonyOS 上不生效）
- **保持常亮**：`svc power stayon` + 30 分钟息屏 + 息屏自动唤醒，等待期间每 15 秒点一下屏幕
- **日志落盘**：`logs\run-yyyyMMdd.txt`，含每轮耗时与「截图/解码/识别」性能数据

## 使用

1. 手机开「开发者选项 → USB 调试」，数据线连电脑，手机弹窗点「允许 USB 调试」（勾一律允许），USB 模式选「传输文件」
2. 双击 `AD跳汽水助手win+android版.exe`
3. 右侧出现手机画面后，登录汽水音乐
4. 轮间隔按需改（默认 3 秒），点「开始挂机」

## 关键实现要点

- 广告页是穿山甲 SDK 自绘（`ExcitingVideoActivity`），`uiautomator dump` 只能拿到 5–8 个无文字容器节点，所以**按钮靠画面识别**：
  - 「领取成功」：从真实截图裁出的模板 `template_claim.png`（220×52）做半分辨率灰度匹配 + 稀疏点预筛
  - 「继续观看/领取奖励」：绿色药丸检测（y 0.38–0.74H 内连续绿色段 ≥35% 屏宽，判据 `G≥105 && G-R≥45 && G-B≥35`）
- 判页用 `dumpsys window | grep -m1 mCurrentFocus`，比 `uiautomator dump` 快一个数量级
- 常驻 `adb shell` 会话 + 哨兵 echo，把 `input tap` 从 97ms 压到 62ms、`dumpsys` 从 375ms 压到 94ms
- 截图是硬瓶颈：`screencap -p` 是设备端 PNG 编码成本（~1s，939KB），RAW 反而更慢（1.19s / 11MB），所以只能减少抓屏次数

详细规则、实测数据、弹窗规律见：

- `广告流程与操作规则.md` —— 判读顺序、直播间退出、性能改造与实测表
- `弹窗规律.md` —— 弹层类型、出现时间（31/27/20/10 秒）、坐标表、各选项后果

## 配置 `config.ini`

```ini
[app]
package=com.luna.music      ; 汽水音乐包名
maxIdleRounds=10            ; 连续多少轮领不到就退出（判定当日额度用完）
intervalSeconds=3           ; 轮间隔秒数
muteAd=1                    ; 是否把媒体音量调到 adVolume
adVolume=1                  ; 目标音量
stopMirrorOnStart=1         ; 挂机时停投屏（更快）
```

## 自行编译

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe ^
  /codepage:65001 /out:AD跳汽水助手win+android版.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xml.dll src\Program.cs
```

注意：系统自带的是 C# 5 编译器，**不能用字符串插值（$"..."）、`?.`、`nameof`**。

## 目录

```
src\Program.cs                     全部源码
template_claim.png                 「领取成功」识别模板
config.ini                         配置
adb.exe / AdbWinApi.dll / AdbWinUsbApi.dll
scrcpy\                            投屏组件（scrcpy 5.x）
logs\                              运行日志（按天）
backup\                            历次版本 exe 备份
```

## 版本

| 版本 | 变更 |
| --- | --- |
| v1.6 | 上游原版（读控件文字找按钮，在自绘广告页基本失效） |
| v2.2 | 改为画面识别：绿色药丸 + 「领取成功」模板；音量从静音改成调 1 |
| v3.x | 常驻 shell、半分辨率匹配、帧间等待 1.1s→0.15s、日志落盘 |
| v4.3 | 固定判读顺序；直播间「×」两连点 + 返回键兜底 |
| v5.0 | 借鉴开源版：清残留 scrcpy、跳出外部页自动返回、会员弹窗点遮罩、入口点击验证 |
| v5.1 | 新增「挂机时停投屏」，单帧截图 1.9s→1.1s，一轮 20s→15s；改名「AD跳汽水助手（win+android版）」 |

## 说明

仅供个人自动化学习与自用，请遵守汽水音乐的用户协议；脚本只是模拟点击，不修改 App、不抓取数据。
