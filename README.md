# HexParty · 海克斯开黑局

国服海克斯大乱斗助手，支持选人、强化比较、出装、阵容分析和好友战报。无需订阅。桌面版和网页版使用同一份本地数据。

| 版本 | 如何打开 | 适用场景 |
| --- | --- | --- |
| Windows x64 桌面版 0.3.0 | [从源码构建](desktop/README.md) 后运行 **HexParty.exe** | 自动读取双方阵容，识别三张或四张候选和重掷，按已选强化调整浮窗和出装，赛后生成匿名战报 |
| 手动网页版 | 下载并解压仓库，用 Edge 或 Chrome 打开 [index.html](index.html)，保留同目录的 src、assets 和 data | 无需客户端或屏幕权限。手填或粘贴，适合离线查资料和补录战绩 |

[中文使用说明](使用说明.md) · [构建和验证](desktop/README.md) · [数据和许可](NOTICE.md)

**先看一局**　点「体验一局」→「自动演示」。金克丝重掷中间一张，选到「升级：无尽之刃」。下一轮「双发快射」会提示联动。无尽买完后，浮窗和出装页一起换成后续成装。演示不连接游戏，也不移动鼠标。

实战设计为在游戏中照常点牌。桌面版只在确认对局且游戏位于前台时读取候选标题的小块区域。两次识别稳定后，默认检测鼠标主键。按下和松开落在同一张牌上，且选牌界面持续消失时，助手才推断你选了它。快速点选、遮挡、随机转换和布局变动都可能引起漏记或误判。可以关闭「自动记牌」保留画面推荐，或暂停全部读取。

战报会核对对局编号和阵容，注明强化来自本人结算栏还是助手记录。没有拿到胜负时显示未知。程序不代选、不自动购买、不读游戏内存、不上传战绩。客户端接口和游戏布局可能变化。本项目尚未完成 Riot 或国服运营方登记审核，未在国服真人对局中验证。使用前请核对[官方规则](https://developer.riotgames.com/docs/lol)。

## Shared features

- **Draft.** Lock up to five champions and list up to fifteen alternatives. The app evaluates every eligible lineup and explains coverage gaps. The coverage score is a heuristic, not a win probability.
- **Augments.** Compare up to four candidates. Change play style or mark owned items and prior augments. The catalog shows held-at-end samples. No augment win rates are shipped or inferred.
- **Items.** Check two suggested purchases against prior augments and current gear. Compare up to three core paths, first-item references for Destiny Weapon, common items, situational alternatives and summoner spell pairs. Marking a purchase only changes this local view.
- **Recap.** Enter or paste one to five allies. Review weighted components, choose playful or neutral captions and export a local PNG or text. Aliases are the default. A duo highlight uses a provable lower bound on shared takedowns when the team kill count is known.

Inputs stay in memory until cleared or closed. Exports require an explicit action. The manual browser edition offers Document Picture-in-Picture where supported. The Windows edition uses separate transparent windows and a bundled OCR model. Borderless or windowed mode is recommended. Exclusive fullscreen may hide these windows.

## Build the desktop app

On Windows x64, install .NET SDK 10.0.405, Node.js 22 or later, PowerShell 7.2 or later, the Edge WebView2 Runtime and the Visual C++ x64 Redistributable. The first build fetches pinned and verified resources and NuGet dependencies.

```powershell
pwsh -File tools/package-desktop.ps1
```

The script runs isolated synthetic tests before producing `dist/HexParty-Desktop/HexParty.exe` and `dist/HexParty-0.3.0-win-x64.zip`. No real matches, screen captures or credentials belong in this repository. See [the desktop guide](desktop/README.md) for connection boundaries, fallback rules and the real-game acceptance checklist.

## Build and test the standalone browser app

Node.js 22 or later is recommended. No npm packages are needed for normal use, unit tests or the offline build.

```sh
node --test tests/*.test.cjs
node tools/build.mjs
```

Open `dist/HexParty.html` to run the standalone edition. The file embeds the interface, logic, notices, artwork and data. For browser verification install development dependencies and run the following with an installed Chrome. Set the CHANNEL environment variable to msedge to select Edge.

```sh
npm ci
npm run browser
```

The browser test opens both the source and a copy of the single file from a Unicode path, disables network access, exercises all four views and checks exported images, anonymous text, empty inputs, error recovery, layout widths and supported picture-in-picture behavior.

## Data and maintenance

[Data provenance and restrictions](NOTICE.md) · [Official policies](https://developer.riotgames.com/docs/lol)

The checked-in snapshot covers 173 champions, 238 augments, 108 completed items and 514 build routes. It is pinned to normal rules in 16.24. It does not update automatically. Rebuilding the standalone HTML uses only the checked-in files. To reproduce a data import after installing the dev dependencies, run `node tools/snapshot.mjs .cache/v29 data-v29`. This downloads referenced public inputs, checks upstream statistical file digests, joins static IDs and recompresses icons. The Tencent URLs are mutable. Compare the recorded static digests and review differences before replacing the snapshot. For a new patch, review the version guard, official data version, IDs, equipment exclusions, mechanic interactions and all manual strings before updating the tests. Never mix event samples into a normal snapshot.

The rules live in [engine.js](src/engine.js). The overall score for a draft covers six roles and rewards a second frontliner or sustained damage dealer. Augment ranking combines frequency, play style, item fit and explicit synergies or conflicts. It does not predict outcomes. The [recap model](src/report.js) excludes missing metrics for the whole group, normalizes available weights per role and computes a single-match entertainment score. It is not an official rating or persistent skill estimate.

## License

[MIT](LICENSE) for original code. The included statistics by [czgreat](https://github.com/czgreat/aramhex-data) are [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). Game data and artwork retain their respective rights. See [NOTICE.md](NOTICE.md) for modifications, noncommercial limitations and registration status.

HexParty is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.
