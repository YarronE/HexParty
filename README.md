# HexParty · 海克斯开黑局

A local Chinese companion for League of Legends ARAM Mayhem. It works offline with manual inputs. There is no account, client connection, background capture, telemetry, remote API or subscription.

**中文上手**　下载并解压源码，双击 [index.html](index.html)，用新版 Edge 或 Chrome 打开。保留同目录的 src、assets 和 data。[使用说明](使用说明.md) 包含三选一、五人组队和战报示例。

## Use

- **Draft.** Lock up to five champions and list up to fifteen alternatives. The app evaluates every eligible lineup and explains coverage gaps. The coverage score is a heuristic, not a win probability.
- **Augments.** Compare up to three candidates. Change play style or mark owned items and prior augments. The catalog shows held-at-end samples. No augment win rates are shipped or inferred.
- **Items.** Compare up to three core paths, first-item references for Destiny Weapon, common items, situational alternatives and summoner spell pairs. Marking a purchase only changes this local view.
- **Recap.** Enter or paste one to five allies. Review weighted components, choose playful or neutral captions and export a local PNG or text. Aliases are the default. A duo highlight uses a provable lower bound on shared takedowns when the team kill count is known.

All session inputs stay in memory. Reloading clears them. The optional compact window requires Document Picture-in-Picture in a supporting browser. Exclusive fullscreen games may cover it. Use a second display or borderless mode if appropriate. Nothing reads the game process or controls the client.

## Build and test

Node.js 22 or later is recommended. No npm packages are needed for normal use, unit tests or the offline build.

```sh
node --test tests/core.test.cjs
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

The checked-in snapshot covers 173 champions, 238 augments, 108 completed items and 514 build routes. It is pinned to normal rules in 16.24. It does not update automatically. Rebuilding the app uses only the checked-in files. To reproduce a data import after installing the dev dependencies, run `node tools/snapshot.mjs .cache/v29 data-v29`. This downloads referenced public inputs, checks upstream statistical file digests, joins static IDs and recompresses icons. The Tencent URLs are mutable. Compare the recorded static digests and review differences before replacing the snapshot. For a new patch, review the version guard, official data version, IDs, equipment exclusions, mechanic interactions and all manual strings before updating the tests. Never mix event samples into a normal snapshot.

The rules live in [engine.js](src/engine.js). The overall score for a draft covers six roles and rewards a second frontliner or sustained damage dealer. Augment ranking combines frequency, play style, item fit and explicit synergies or conflicts. It does not predict outcomes. The [recap model](src/report.js) excludes missing metrics for the whole group, normalizes available weights per role and computes a single-match entertainment score. It is not an official rating or persistent skill estimate.

## License

[MIT](LICENSE) for original code. The included statistics by [czgreat](https://github.com/czgreat/aramhex-data) are [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). Game data and artwork retain their respective rights. See [NOTICE.md](NOTICE.md) for modifications, noncommercial limitations and registration status.

HexParty is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.
