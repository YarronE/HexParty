# HexParty · 海克斯开黑局

国服排位 BP 与海克斯大乱斗助手。排位看选人和禁用，大乱斗看选人、强化、出装和好友战报。推荐和战报在本机运行，断网也能查询和演示。Windows 版可以在局外更新数据。需要解读时，可另用本机 Codex 的 ChatGPT 订阅。

| 版本 | 如何打开 | 适用场景 |
| --- | --- | --- |
| Windows x64 桌面版 0.6.0 | [从源码构建](desktop/README.md) 后运行 **HexParty.exe** | 排位按分路、打法和双方阵容推荐。大乱斗比较初选卡，局内跟随重掷和选牌，按对方装备与可见强化调整出装，满装评估换装，赛后生成匿名战报 |
| 手动网页版 | 下载并解压仓库，用 Edge 或 Chrome 打开 [index.html](index.html)，保留同目录的 src、assets 和 data | 无需客户端或屏幕权限。手填或粘贴，适合离线查资料和补录战绩 |

[中文使用说明](使用说明.md) · [构建和验证](desktop/README.md) · [数据和许可](NOTICE.md)

**0.6.0**　排位会看伤害构成、控制衔接、开团和反开时机。海克斯按已选强化和现有装备判断打法。展开出装页的估算，可以对比承伤、参考伤害、穿透和换装差价。识别到金币不足时先提示保留。

**更新和解读**　点右上角的版本号查看数据来源、检查结果和自动更新开关。断网时沿用本机已验证的数据。点「Codex 解读」先预览，确认后才联网使用本机 ChatGPT 订阅额度。助手不会要求输入 API 密钥，也不会把截图、昵称、账号或偏好文件发送给模型。手动网页版没有这两个联网入口。

**排位 BP**　点「排位BP」→「试试示例」，在同一套阵容里切换「扛伤」和「输出」。点星标设为常玩。首开不预设分路或英雄。单／双排及灵活组排可用时跟随客户端，已锁定就收起。选人接口不可用时，在前台尝试核对两边头像和顶部禁用栏，显示「画面推断」。画面不能确认队列、分路、拥有情况或是否锁定，缺少的位置和英雄可以手动补齐。

**海克斯大乱斗**　点「体验一局」→「自动演示」。先比较初选卡和备选，再跟着金克丝重掷和选牌。无尽买完后看下一件。到六格满装时，对方阿木木堆起护甲，再出现回复强化，换装建议会从多米尼克领主的致意变成凡性的提醒。演示不连接游戏，也不移动鼠标。

**选人看客户端右侧**　 比较本人两三张初选卡。选定后只比较当前英雄与备选池，看推荐能补哪些职责。无队友信息时先看英雄样本。客户端接口不可用时，尝试从前台选人区域识别。普通大乱斗与海克斯的界面可能相同，画面推断会按海克斯模式给建议。

**选完牌看屏幕上方。** 游戏在前台时，助手读取候选标题的小块区域。连续两次认出完整候选后，在每张牌上方给建议。选完后，屏幕上方改为显示「下一件」、装备总价、推荐理由和后一件备选。买入后自动更新。识别到六格已满时，有明确收益才提示「可换下 → 可换入」，否则保留现装。主窗「海克斯」页也会显示下一件，点装备可看完整路线。想先看布局，在「体验一局」中点「进入对局」→「看悬浮窗」→「选牌后 · 看出装」。

**看对面怎么出。** 对手已买的成装来自本机公开对局接口。游戏在前台时，按住 Tab 打开默认计分板，助手会尝试读取对方强化图标。图标推断按行显示，共用图案只计入共同效果。点「出装」可看触发建议的装备或强化，纠错、忽略或手动补充。默认开启「选人 / Tab」画面识别，关闭它仍保留接口同步和自己的选牌识别。暂停可停止全部读取。

**记牌有两种依据。** 确认对局和稳定候选后，默认检查主键是否在同一张牌内按下和松开，并核对面板持续消失。如果读不到按键变化，会在标题消失时核对一次指针卡位。该处还要连续亮起、变暗并持续退场，才记为「画面推断」。可能漏记或误判。「待确认」中的候选不会参与计算。可关闭「自动记牌」保留画面推荐，或暂停全部读取。

战报会核对对局编号和阵容，注明强化来自本人结算栏还是助手记录。没有拿到胜负时显示未知。程序不代选、不自动购买、不读游戏内存。只有主动确认战报解读，才会向 Codex 发送预览中的匿名战报数值。客户端接口和游戏布局可能变化。国服有限实测已观察到三张候选、单张重掷和局末战报。一次画面推断得到玩家核对，尚未验证全程成功率、四选一实战和详细结算。选人、计分板识别与满装换装经过合成回放或公开样例验证，国服真实对局覆盖率仍待测。项目尚未完成 Riot 或国服运营方登记审核。使用前请核对[官方规则](https://developer.riotgames.com/docs/lol)。

## Shared features

- **Ranked draft.** Five positions, six play styles and up to three recommendations. Choose a role or use the client's assignment. Your eligible favorites keep at least one slot. Bans avoid ally hovers and favorites. Draft logic uses champion abilities, role coverage and team interactions. No ARAM win rates enter these rules. The assistant never selects a champion or performs a ban.

- **Draft.** Lock up to five champions and list up to fifteen alternatives. The app evaluates every eligible lineup and explains coverage gaps. The coverage score is a heuristic, not a win probability.
- **Augments.** Compare up to four candidates. Change play style or mark owned items and prior augments. The catalog shows held-at-end samples. No augment win rates are shipped or inferred.
- **Items.** Check two suggested purchases against prior augments and current gear. Compare up to three core paths, first-item references for Destiny Weapon, common items, situational alternatives and summoner spell pairs. Marking a purchase only changes this local view.
- **Recap.** Enter or paste one to five allies. Review weighted components, choose playful or neutral captions and export a local PNG or text. Aliases are the default. A duo highlight uses a provable lower bound on shared takedowns when the team kill count is known.

Drafts and match inputs stay in memory until cleared or closed. A manually chosen lane, play style, starred champion IDs, the update switch and verified public data may persist on this device. Reset them from the favorites panel. Exports require an explicit action. The manual browser edition offers Document Picture-in-Picture where supported. The Windows edition uses separate transparent windows and a bundled OCR model. Borderless or windowed mode is recommended. Exclusive fullscreen may hide these windows.

## Build the desktop app

On Windows x64, install .NET SDK 10.0.405, Node.js 22 or later, PowerShell 7.2 or later, the Edge WebView2 Runtime and the Visual C++ x64 Redistributable. The first build fetches pinned and verified resources and NuGet dependencies.

```powershell
npm ci
pwsh -File tools/package-desktop.ps1
```

The script runs isolated synthetic tests before producing `dist/HexParty-Desktop/HexParty.exe` and `dist/HexParty-0.6.0-win-x64.zip`. No real matches, screen captures or credentials belong in this repository. See [the desktop guide](desktop/README.md) for connection boundaries, fallback rules and the real-game acceptance checklist.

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

The browser test opens both the source and a copy of the single file from a Unicode path, disables network access, exercises all five views and checks exported images, anonymous text, empty inputs, error recovery, layout widths and supported picture-in-picture behavior.

## Data and maintenance

[Data provenance and restrictions](NOTICE.md) · [Official policies](https://developer.riotgames.com/docs/lol)

The checked-in snapshot covers 173 champions, 238 augments, 108 completed items and 514 build routes. The manual edition is pinned to 16.24 normal mode. On Windows the desktop host checks compatible public data outside games, with an opt-out and offline fallback. Rebuilding the standalone HTML uses only the checked-in files. To reproduce a data import after installing the dev dependencies, run `node tools/snapshot.mjs .cache/v29 data-v29`. This downloads referenced public inputs, checks upstream statistical file digests, joins static IDs and recompresses icons. The Tencent URLs are mutable. Compare the recorded static digests and review differences before replacing the snapshot. For a new patch, review the version guard, official data version, IDs, equipment exclusions, mechanic interactions and all manual strings before updating the tests. Never mix event samples into a normal snapshot.

[tools/combat.mjs](tools/combat.mjs) rebuilds the numerical supplement from versioned static assets. It checks the normalized digest before writing [data/Combat.js](data/Combat.js). The [projection](src/value.js) uses fixed reference attacks to compare items against visible resistances. Missing growth data disables the affected attack estimates and numerical reranking. The [ranked evaluator](src/ranked.js) uses curated lanes and ability interactions. These require review with each release.

The core rules live in [engine.js](src/engine.js). The overall score for a draft covers six roles and rewards a second frontliner or sustained damage dealer. Augment ranking combines frequency, play style, item fit and explicit synergies or conflicts. It does not predict outcomes. The [recap model](src/report.js) excludes missing metrics for the whole group, normalizes available weights per role and computes a single-match entertainment score. It is not an official rating or persistent skill estimate.

## License

[MIT](LICENSE) for original code. The included statistics by [czgreat](https://github.com/czgreat/aramhex-data) are [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). Game data and artwork retain their respective rights. See [NOTICE.md](NOTICE.md) for modifications, noncommercial limitations and registration status.

HexParty is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.
