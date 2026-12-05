# Mend Antivirus embedded assets

All downloads occur at build-authoring time. `MendCore` performs no runtime
asset downloads or other network requests. Keep the supplied license notices
with any redistribution.

## Embedding

MendCore must have assembly name `MendCore` and:

```xml
<ItemGroup>
  <PackageReference Include="Avalonia" Version="11.3.9" />
  <PackageReference Include="NAudio" Version="2.2.1" />
  <AvaloniaResource Include="Assets\**" />
</ItemGroup>
```

- Font family: `avares://MendCore/Assets/Fonts#Manrope`.
- App icon: `src/MendCore/Assets/mend-shield.ico` for the Windows executable.
- Avalonia window icon: `avares://MendCore/Assets/mend-shield.ico`.
- Shield image: `avares://MendCore/Assets/mend-shield.png` (256 × 256, transparent).
- Editable shield: `Assets/mend-shield.svg`.
- SVGs are source assets; using them directly in Avalonia requires an SVG
  renderer. Built-in Avalonia bitmap loading can use the supplied shield PNG.
- `Sound.Play("Click")`, `Sound.Play("Hover")`, `Sound.Play("Success")`,
  `Sound.Play("Error")`; a `.mp3` suffix is also accepted.

## Manrope / SIL Open Font License 1.1

- Source: Google Fonts, `google/fonts`, revision
  `4662aa00aa3cbe69de11428b65ead922c2ab9683`, `ofl/manrope/Manrope[wght].ttf`.
- Copyright 2018 The Manrope Project Authors.
- Notice: `Assets/Licenses/Manrope-OFL.txt`.
- Shipped static instances: `Manrope-Regular.ttf` (400),
  `Manrope-Medium.ttf` (500), `Manrope-SemiBold.ttf` (600),
  `Manrope-Bold.ttf` (700), under `Assets/Fonts/`.
- Instances were made from the upstream variable font with fontTools;
  style/family metadata is normalized for desktop font selection. The
  upstream OFL notice declares no reserved font name. Family remains `Manrope`.
- Verified all Russian uppercase/lowercase letters including `Ё` / `ё`
  in every instance. The font software remains under OFL, not the app license.

## Lucide / ISC

- Source: <https://github.com/lucide-icons/lucide/tree/0.468.0/icons>.
- Notice: `Assets/Licenses/Lucide-ISC.txt` from the same pinned release.
- Original icon SVGs remain unmodified in `Assets/Icons/`.
- Red Mend shield is the Lucide `shield-check` artwork with stroke
  `#FF4D58` (Round 2 replaces purple); PNG and ICO are conversions of exactly those paths.
- ICO contains 16, 24, 32, 48, 64, 128, and 256 pixel images.
- Supplied icon names:

  `activity`, `arrow-left`, `check`, `chevron-down`, `chevron-right`,
  `circle-check`, `circle-help`, `circle-user-round`, `download`, `external-link`,
  `eye`, `file-warning`, `folder-open`, `globe`, `hard-drive`, `lock-keyhole`,
  `log-out`, `minus`, `moon`, `palette`, `refresh-cw`, `scan-line`, `settings`,
  `shield`, `shield-check`, `sparkles`, `square`, `sun`, `terminal`,
  `triangle-alert`, `user-round`, `volume-2`, `volume-x`, `x`.

## Owner-provided audio

Downloaded unmodified from the four exact requested URLs:

- <https://raw.githubusercontent.com/RbxTheNightByte/Mend-Antivirus/main/Assets/Sfx/Click.mp3>
- <https://raw.githubusercontent.com/RbxTheNightByte/Mend-Antivirus/main/Assets/Sfx/Hover.mp3>
- <https://raw.githubusercontent.com/RbxTheNightByte/Mend-Antivirus/main/Assets/Sfx/Success.mp3>
- <https://raw.githubusercontent.com/RbxTheNightByte/Mend-Antivirus/main/Assets/Sfx/Error.mp3>

All four decoded fully with FFmpeg without errors. No public audio license
is asserted: these are included at the owner's explicit direction; the owner
must have the right to redistribute them.

NAudio playback changes the announced PCM sample rate by a randomly selected
factor in `[0.95, 1.15)`; this simple pitch effect also changes duration. Playback
is memory-only, Windows-only, capped to avoid excessive overlap, and quietly
ignores missing/corrupt audio, unsupported codecs/rates, and unavailable devices.
Hover is throttled to one trigger per 100 ms.

## Integrity / reproducibility

`Assets/asset-manifest.json` records upstream revisions, exact download URLs,
download checksums, and packaged/derived file checksums.
`Assets/sha256sums.txt` covers packaged fonts, icons, sounds, and notices.
The variable source font is recorded as build input, not shipped alongside the
static instances.

Verification used .NET 8.0.428 on Linux; actual Windows audio output and icon
appearance in Windows Explorer still need a Windows smoke test.
