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
