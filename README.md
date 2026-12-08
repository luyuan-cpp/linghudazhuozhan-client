# 《灵葫大作战》Unity 7000 全主流平台客户端 (`linghudazhuozhan-client`)

采用 **3 大运行时底座 + 1 层 `IPlatformService` 平台适配接口 + 主机预留** 解耦设计：

- **PC / 桌面端底座**：Steam（含 Steam Deck）/ WeGame / Epic / TapTap PC / itch.io（键鼠 + 手柄双输入、Steamworks 票据/邀请/成就/云存档预留、16:9 / 16:10 宽屏安全区）。
- **原生移动端底座**：TapTap / 好游快爆 / B 站 / 4399 / App Store / Google Play / 华为小米 OPPO vivo 应用宝 / 鸿蒙 HarmonyOS NEXT（虚拟摇杆与触控手势、刘海屏/折叠屏安全区、ASTC 6x6）。
- **WebGL / WASM 小游戏与网页底座**：微信 `wx.*` / 抖音 `tt.*` / 快手 `ks.*` / QQ / B 站 / 支付宝 / 快游戏 / Discord Activities / YouTube Playables / Poki / CrazyGames / Telegram Mini Apps（纯 WSS/HTTPS 零裸 TCP、`LinghuSocketBridge.jslib`、`cdn_manifest.json` `< 4 MiB` 首包与远端分包）。
- **主机平台预留**：Nintendo Switch（含 Switch 2）/ PlayStation 5 / Xbox Series X|S（统一手柄映射与 UGUI `EventSystem` 焦点导航）。

## 接入与验证

在主控仓根目录先执行：

```powershell
python ./tools/sync_art_to_unity.py
python ./tools/build_cdn_bundles.py
```

然后用 Unity `7000.0.0a22` 打开 `client/`，点击菜单 **`灵葫大作战 / 1. 扫描 Assets/Art 并生成联机主场景与自检`**，或执行批处理：

```powershell
Unity.exe -batchmode -nographics -quit -projectPath ./client -executeMethod Linghu.Editor.LinghuSceneAndVerifyBuilder.BuildAndVerifyBatch
```
