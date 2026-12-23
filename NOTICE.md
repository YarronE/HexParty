# Attribution and scope

HexParty is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.

The MIT license covers the project's original software. It does not relicense third-party data, names, descriptions or art. The bundled edition is for noncommercial use.

## Community statistics

Credit to [czgreat / aramhex-data](https://github.com/czgreat/aramhex-data), [snapshot data-v29](https://github.com/czgreat/aramhex-data/tree/data-v29/patches/16.24/normal), [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). These statistics and their adaptations are subject to attribution and noncommercial terms. Keep this notice and the in-app attribution with copies. No endorsement is implied.

The snapshot covers a sample across seven Chinese regions, using the normal 16.24 rules. It ends at 2026-12-23 11:00 UTC+8. It contains 64,451,257 valid games. No private player identifiers or raw matches are included. The upstream population and exclusions are documented in [meta.json](https://github.com/czgreat/aramhex-data/blob/data-v29/patches/16.24/normal/meta.json).

Changes in data/DB.js include field selection, compact numeric counts, joins by ID, Chinese search keys and effect summaries. We discard augment and equipment win counts and rates. We retain overall champion and spell-pair counts, equipment prevalence and the upstream curated core sequences. Held-at-end counts include random grants and do not capture offer rates, timing, rerolls or causal effects. Equipment statistics use a separate eligible population. The code applies independent heuristics to these data.

## Static game data

- Riot Games [Data Dragon](https://developer.riotgames.com/docs/lol#data-dragon), version 16.24.1 for champion identifiers and champion/item icons.
- Tencent / Riot Games [Chinese champion metadata](https://game.gtimg.cn/images/lol/act/img/js/heroList/hero_list.js) and [KIWI augment metadata and icons](https://game.gtimg.cn/images/lol/act/img/js/kiwi/kiwi_augments.json). The summaries in tools/effects.txt omit unresolved numerical values and are not a full game reference. In-game descriptions take precedence.
- The icons in data/ICONS.js are resized and encoded in WebP. All game-related marks and art belong to their respective owners. The landscape in assets/bridge.webp was generated separately for this interface.

## Distribution status

This is an independent source project for local evaluation. No registration, audit, or authorization from Riot Games or the Chinese operator is claimed. Review [Riot's general policies](https://developer.riotgames.com/policies/general), [League-specific use cases](https://developer.riotgames.com/docs/lol#examples-of-unapproved-use-cases) and the applicable local rules. Complete required registration and review before offering a player-facing service. Do not add augment win rates, automatic gameplay actions, hidden game information, or substitutes for official ranking systems.

## Desktop dependencies and references

- The unmodified Chinese recognition weights come from [PP-OCRv4 via RapidOCR](https://huggingface.co/SWHL/RapidOCR/tree/main/PP-OCRv4). The character table is [PaddleOCR's Chinese dictionary](https://github.com/PaddlePaddle/PaddleOCR/blob/main/ppocr/utils/ppocr_keys_v1.txt). See the [model attribution](desktop/third-party/MODEL_LICENSES.md) and [Apache 2.0 license](desktop/third-party/Apache-2.0.txt). In the Windows archive these files are under `third-party/`. No weights are included in Git.
- Distribution includes .NET, Windows Forms, System.Numerics.Tensors, [ONNX Runtime](https://github.com/microsoft/onnxruntime), and the [WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2). The portable package carries applicable licenses and notices from the resolved NuGet packages. WebView2 Runtime itself is a system prerequisite.
- [Riot's game-client documentation](https://developer.riotgames.com/docs/lol#game-client-api) provides the public TLS root. The host uses it for local connections only. It does not install it on the system. See [League Client API](https://developer.riotgames.com/docs/lol#league-client-api) and the [community schema](https://www.mingweisamuel.com/lcu-schema/lcu/openapi.json) for the non-contractual client integration.
- The starting proportions of the title row were informed by [AramHex](https://github.com/czgreat/aramhex). The Windows host, title segmentation, matching and rendering code here are independent. We tested two example frames from [HexKit](https://github.com/kupakupar/HexKit/tree/fd2d827faa4d528dd5a77a27e143c09893658fa8/docs/images) and an older example from [Nyx0ra](https://github.com/Nyx0ra/lol-aram-mayhem-hextech-helper/tree/26304e461bc9f5028fbe65137741d87116d0f659/docs). Their images and source code are not distributed with this project.
- The [Counterbuild overview](https://github.com/michadasis/Counterbuild) describes visual and mouse evidence for identifying a selection. The state machine and Win32 sampling in this project are independent. The layout and negative tests also used public [English and French examples](https://github.com/Sygnano/aram-mayhem-tracker/tree/464038993e7e8ea7bae7524f071329025bd59cc3/crates/mayhem-vision/tests/fixtures/screens), including a wide four-card layout. No example frames are included.
- Optional post-game slots follow the field conventions in the [community match-history notes](https://github.com/kyle-ewing/aram-mayhem-stats/blob/main/collector/INGEST_CONTRACT.md) and [ReplayBook field list](https://www.fraxiinus.dev/ReplayBook/getting-started/exporting-player-data/). These fields may be absent. No replay files are accessed. Only the local champion's known augment IDs from a verified current-game result can appear under final holdings.
- Item checks use the [16.24 normal item metadata](https://github.com/czgreat/aramhex-data/blob/data-v29/patches/16.24/normal/item_metadata.json) and [Wooglet quest description](https://arammayhem.com/zh-cn/augments/quest-wooglets-witchcap/). Build suggestions and augment interactions are project heuristics.
