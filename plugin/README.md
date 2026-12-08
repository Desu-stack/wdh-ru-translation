# WDHRu — портативная версия перевода

Плагин BepInEx для `With the Devilish Her…`. Переводит интерфейс и сюжет на лету,
не изменяя файлы игры. Используется в `With_the_Devilish_Her_RU_Portable_v1.0.1.zip`.

## Как это работает

1. `TextAsset`-хуки и `TMP_Text`/`Text`-хуки переводят интерфейс.
2. `AppProject.AppManager.ScenarioLocalizationHelper.TranslateScenarioText` и
   `TranslateCharacterName` патчатся через Harmony. Ключ — файл сценария + номер строки,
   с запасным совпадением по исходному английскому тексту (если номера строк в другой
   сборке сдвинулись).
3. Данные лежат в `BepInEx/plugins/WDHRu/*.tsv` в base64; формат описан в `Plugin.cs`.

## Сборка

Нужен .NET SDK 8+ и папка игры с Managed-сборками.

```powershell
dotnet build .\WDHRu.csproj -c Release `
  -p:GameDir="D:\Games\With the Devilish Her…" `
  -p:BepInExDir="D:\Games\With the Devilish Her…\BepInEx"
```

`GameDir` — папка с `WithTheDevilishHer.exe`; `BepInExDir` — папка с `core\BepInEx.dll`.
Готовый `WDHRu.dll` кладётся в `BepInEx\plugins\WDHRu`.

## Данные

TSV-файлы генерируются из `scenario_lines.csv` (сюжет/имена) и `ui_pairs_final.tsv`
(интерфейс). Формат строк:

- `ui_ru.tsv`: `base64(english)\tbase64(russian)`
- `assets_ru.tsv`: `base64(asset_name)\tbase64(original_text)\tbase64(russian)`
- `dlc_assets_ru.tsv`: то же для `dlc_scenario`
- `scenario_ru.tsv`, `scenario_names_ru.tsv`: `base64(file)\tline\tbase64(russian)`
- `scenario_en_ru.tsv`, `scenario_names_en_ru.tsv`: `base64(english)\tbase64(russian)`
- `tutorial_en_ru.tsv`: `base64(english_tutorial_line)\tbase64(russian)`

Кодировка файлов — ASCII (только base64 и цифры), сами тексты внутри — UTF-8.
