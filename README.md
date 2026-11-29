# HoloMahjong English Patch

An unofficial, fan-made English translation for **hololive Mahjong (ホロじゃん)** on Windows.
It turns the menus, rules, character profiles, home-screen chatter, voice-line text and the first story into English.

> Not made, approved or supported by COVER Corporation or Aiming Inc. All game content belongs to them.

## Get the game first

This patch only translates the game, it does not include it. Please get hololive Mahjong from the official source:

- **Official site:** https://www.holo-jong.com/
  On a PC, open the site and press **「Windows版をダウンロード」** (Download the Windows version), run the installer, then start the game once from the 『ホロじゃん』 desktop icon.
  Requirements (official): Windows 11, Intel Core i3 8th gen or better, 4 GB RAM, GeForce GTX 760 or equivalent.
- **Official web store:** https://store.holo-jong.com/
- Also on iOS and Android (Japan): links on the official site. This patch is for the **Windows** version only.

If you enjoy the game, support the talents and the developers by playing, following the official channels, and buying from the official store. 💙

## Use at your own risk

Changing the game client can break the game's Terms of Service, and your account could be suspended or banned.
You alone are responsible for your account. If that worries you, don't install the patch.

## Install

1. Download `HoloMahjongEN-Patcher-<version>.exe` and run it.
   Windows may show "Windows protected your PC" because the file isn't signed: click **More info → Run anyway**.
2. The patcher finds the game by itself. If it doesn't, click **Browse…** and pick `HoloMahjong.exe`.
3. Read the warning, tick **I understand and accept the risk**, and press **PATCH IT!**
<<<<<<< HEAD
4. Start the game as usual. **The first start takes 1–2 minutes** while the patch sets itself up (it needs internet). After that it starts normally.

**Update:** run a newer patcher and press **UPDATE PATCH**.
**Remove:** open the patcher and press **Remove patch**. The game goes back to the original Japanese.
If the game is installed in a protected folder (e.g. Program Files), the patcher asks to restart itself as administrator.
=======
4. Start the game as usual. **On the first start a black text window appears for 1–3 minutes** while the patch sets itself up (it needs internet). Leave it open: the game window appears when it's done. After that the game starts normally, without that window.

**Update:** run a newer patcher and press **UPDATE PATCH**.
**Remove:** open the patcher and press **Remove patch**. The game goes back to the original Japanese.
The patcher never uses administrator rights. If the game sits in a protected folder (e.g. under Program Files), move or reinstall it to a normal folder such as `C:\Games\HoloMahjong` first.
>>>>>>> 15a89bf6ab0dabe218d751a7240fdf0dd6d252a9

## What is translated

- All menus, buttons, dialogs, rules pages, missions, shop, gacha, items, titles and stamps.
- Every character's profile, home-screen chatter and voice-line text (taken from the game's own data, so you don't have to visit each character first).
- The first story scene for all 37 talents you can pick, written in each talent's voice (Iroha's "de gozaru", Miko's "nye" …).
- Main-menu art with Japanese drawn in (Ranked Match, Mode Select, footer tabs, Missions …), redrawn in the game's style.
- **Coming next:** English subtitles for the intro movie.
- **Stays Japanese:** voices, in-game news pages (web pages), and anything players type themselves (nicknames, comments, tournament names, rankings).

### Translation style

- Yaku, points and calls stay in romaji, like the English riichi community uses them: Riichi, Ron, Tsumo, Pon, Chii, Kan, Tenpai, Ippatsu, Pinfu, Han, Fu, Dora, Mangan, Yakuman …
- Everything else is plain English: East-Only Game, East-South Game, 3-Player, Red Dragon, North Dora, Characters / Dots / Bamboo …
- Talent names follow their official English names from hololive's website (e.g. Robocosan, Oozora Subaru, Akai Haato).
<<<<<<< HEAD

## FAQ

**The game updated and some text is Japanese again.** New content brings new text. It shows in Japanese until the next patch update covers it; the rest keeps working.

**Will it touch my save or my account?** It doesn't change your save and sends nothing to the game's servers; it only replaces text and images on your screen. On the first start BepInEx downloads Unity support libraries from `unity.bepinex.dev` (that's the 1–2 minute wait). The ban risk above still applies.

**My antivirus complains.** The patch uses BepInEx, a widely used open-source mod loader, which some antivirus tools flag. The patcher and our plugin are built from the code in this repository; BepInEx and XUnity.AutoTranslator are their official upstream releases (pinned by checksum in `tools/build_payload.py`).

## How it works (developers)

| Part | Path |
|---|---|
| Game-side plugin (BepInEx 6 IL2CPP): hooks the game's own text classes, swaps baked-text images, movie subtitles | `probe/` → `HoloMahjongEN.dll` |
| Translation pack (XUnity.AutoTranslator format) + resize rules | `translations/en/Text/` |
| Repainted UI atlases + the repaint tool and its per-atlas specs | `translations/en/Texture/`, `art/repaint.py`, `art/specs/` |
| Translator (claude CLI + glossary checks: romaji only for yaku/points/calls, banned-romaji list, official names) | `tools/translate.py`, `glossary.tsv` |
| Text sources: story scenarios from the asset cache, master data the game loads (dev dump mode) | `tools/extract_scenarios.py`, `tools/master_strings.py`, `tools/master_capture.py` |
| Patcher app (WPF, .NET Framework 4.8, payload embedded) | `patcher/` |

Build a release:

```bash
dotnet build probe -c Release                 # plugin
python -I tools/build_payload.py              # BepInEx + AutoTranslator (sha256-pinned) + our files -> patcher/payload.zip
dotnet build patcher -c Release               # -> patcher/bin/Release/net48/HoloMahjongEN-Patcher.exe
patcher/bin/Release/net48/HoloMahjongEN-Patcher.exe --selftest   # install + uninstall into a fake game folder, exit 0 = ok
```

The plugin project references the BepInEx interop assemblies generated in a local test copy of the game (set by `Lab` in `probe/LangProbe.csproj`).
Extracted game data (`source/`, `dump/`) and other players' names (`translations/review/`) never go into git.

=======
  
>>>>>>> 15a89bf6ab0dabe218d751a7240fdf0dd6d252a9
## Credits

- hololive Mahjong © COVER Corporation / Aiming Inc. — https://www.holo-jong.com/
- BepInEx (LGPL-2.1), XUnity.AutoTranslator (MIT), HarmonyX / Il2CppInterop / Cpp2IL (MIT), Fredoka font (SIL OFL 1.1). See `release/NOTICES.txt`.

This is a non-commercial fan project. If you are a rights holder and want something changed or taken down, please open an issue.
