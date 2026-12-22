# PoolDesk 2.6.0

**[English](#english) · [Русский](#русский)**

[Download the latest release](https://github.com/abzalzh/PoolDesk/releases/latest) · [Installation](#installation-and-updates) · [Training](#solo-and-team-training) · [FAQ](#faq) · [Changelog](CHANGELOG.md) · [Test report](TEST-REPORT.md)

[![GitGem](https://gitgem.org/api/badge/github/abzalzh/PoolDesk.svg)](https://gitgem.org/github/abzalzh/PoolDesk)

## English

PoolDesk is an unofficial Windows x64 companion for osu!stable. Import a tournament pool, build collections for each slot and keep a local record of solo or team practice. The app uses C#, .NET 10 and Windows Forms. Most features work without an account.

![Tournament selection and local difficulty status in PoolDesk](docs/screenshots/tournament-en-260.png)

### Installation and updates

1. Choose **PoolDesk-…-Setup.exe** from [Releases](https://github.com/abzalzh/PoolDesk/releases/latest). For portable use, extract the entire **win-x64.zip** to a writable folder and run **PoolDesk.exe**. Choose the compiled package, since GitHub's source archives contain code. The latest public release may predate this branch.
2. Compare the download with `SHA256SUMS.txt` from the same build. On Windows, run `Get-FileHash .\PoolDesk-2.6.0-Setup.exe -Algorithm SHA256` for a 2.6.0 installer. The desktop runtime is bundled. The star calculator may need the x64 Microsoft Visual C++ runtime.
3. Open **Settings → osu!stable** and check the folder containing `osu!.exe`. PoolDesk reads the configured Songs location. Close stable before installing or editing collections.
4. **Settings → About** offers a manual check and an optional daily startup check. Read the release notes, download Setup inside PoolDesk and confirm the launch separately. The app verifies the repository, version, size and [GitHub asset SHA-256](https://docs.github.com/en/rest/releases/assets). Without a verifiable installer it stops. Setup installs the Windows app. A portable folder remains unchanged.

### Features

| Goal | Where to start |
| --- | --- |
| Continue the last pool, resume practice or inspect a job | Home |
| Select difficulties from an osu!Collector collection | Download maps |
| Combine stages, split by slot or check an entire pool | Tournaments |
| Inspect, merge, export and restore local collections | My collections |
| Record attempts, plan lineups and compare players | Practice |
| Pause, retry, cancel, inspect or undo a job | Downloads |

Press Ctrl+L to open a tournament or collection link from any page. Ctrl+O opens a pool file. Ctrl+F focuses search in maps, tournaments, local collections and downloads. F10 opens the menu and Esc closes it. Right-click a difficulty or use Shift+F10 for links, IDs, local audio, its folder and actions to add it to a project or collection.

### Tournament mappools

Open a public [osu!Collector](https://osucollector.com/) tournament link, a saved JSON pool or a CSV. Choose **Install** to review the number of selected maps, filtered maps or all maps in the current stage. Clear **Add to collection** for a files-only install. Use **Stages and slots** to select rounds and slots together. All stages start selected. Clear the slot selection to include every slot in the chosen rounds. **Split by slot** creates or extends one collection per slot. Review the names and counts before installing. Change naming templates in **Settings → osu!stable** with `{pool}`, `{stage}` and `{slot}`.

For example, choose NM1 and HD1, then deselect qualifiers to prepare two collections for the bracket. Keep split off to put both into one named collection. Multiple collections are committed individually. Cancelling preserves previously completed groups and their undo records.

**More → Check entire tournament** scans every stage. **Install missing tournament maps** fills gaps in Songs without editing collection membership. To repair an existing collection, choose **More → Repair collection**, select its exact name and the relevant slots, then confirm. Matching local difficulties are linked without a download. A different checksum requires the correct revision. PoolDesk preserves older files and personal additions.

![Choosing stages and slots](docs/screenshots/batch-250.png)

### Collection management

Search by artist, title, creator or beatmap ID, then filter by difficulty, status and local availability. Paste a full osu! beatmap link to match an exact difficulty. Space toggles a row and Ctrl+A checks the visible rows. Use **Selected only** to review your choices. Changing the filter keeps earlier selections. An archive can supply a missing difficulty after verification. Without a source MD5 only the ID can be checked.

The manager reads `collection.db` and Songs separately. Inspect missing files, open an entry's details or export a collection. Back up before a restore. A restore replaces the collection database after confirmation. Merging adds entries. Editing membership leaves the files in Songs intact.

Use Ctrl+O or drop a single file on Home. PoolDesk reads the JSON source type. A CSV with a stage or slot column opens as a tournament. Without either column it opens as a collection. The file buttons inside the two pages let you choose a specific context. For CSV use UTF-8, decimal points and a header row. The first four fields below are required.

```csv
beatmapId,beatmapsetId,title,difficulty,stage,slot,stars,bpm,length,creator,status,checksum,downloadBytes,cs,ar,od,hp,mode
```

### Smart Sync

Install a uniquely named stage or the entire tournament in one collection. Reopen the same source and choose **Smart Sync**. The preview compares stages, slots, IDs and checksums. Review replacements and new maps. Removing older PoolDesk entries is opt-in. A failed download leaves the previous collection unchanged. Practice history and local files remain available. Individual slot batches and arbitrary selections do not create a full-stage snapshot.

![Smart Sync preview](docs/screenshots/smart-sync.png)

### Solo and team training

Select a manual attempt and press Enter or double-click to correct it. Deletion requires confirmation. Results from scores.db and the osu! API stay read-only. On small screens **More** holds project, team, import and statistics tools.

1. Create a project and import a pool. Add teammates and set the team size under **Roster**. Mark map priorities, Pick, Ban or Protect and notes in the map plan.
2. For solo practice, start with **Practice planner**. The queue highlights unplayed maps, small samples and inconsistent accuracy. Record a few runs using the same scoring system and mods.
3. Open **Team sheet**. Choose ScoreV1, ScoreV2 or lazer and the mod filter. Slot mods follow the configured slot rule. For FM or custom slots select the exact mod combination you want to compare. Rulesets and players stay separate.
4. Double-click a player cell to record a run. Switch between best score, median score, median accuracy, median misses and attempt count. A star marks the best value in that row. A dash means no matching samples. The graph follows scores in time order.
5. The suggested lineup ranks players by their median scores for that map. Parentheses show sample counts. The estimate is the sum for a full lineup. Review availability and sample sizes before using it. **Export CSV** writes the displayed metric for Excel or Google Sheets. Project JSON is the portable copy with attempt history.
6. To import several results at once, select a player, choose **scores.db…**, match the local username and review the preview. PoolDesk reads a temporary copy. Only supported osu!standard scores with a unique active MD5 match are imported. Duplicate results are skipped. The optional osu! API action uses the user's own OAuth application for public recent results. It is separate from Collector metadata.

![Team comparison in the light theme](docs/screenshots/team-250.png)

### Downloads, privacy and data safety

- **Settings → Downloads** limits combined map transfers in MiB/s. Zero removes the cap. Pause time is excluded from the transfer rate. ETA needs a known total.
- **Settings → Mirrors** checks a small sample from each mirror. Automatic selection tries the quickest successful response first and keeps fallback mirrors. A successful probe cannot guarantee that a given map or checksum is available.
- Collector responses are cached in memory for 20 seconds. Requests are spaced out and rate limits trigger a cooldown. Remote requests go to the relevant services, including GitHub for updates. The osu! API secret and token stay in memory for the session.
- Settings, recent sources, history, logs, jobs and projects live in `%LOCALAPPDATA%\PoolDesk`. **Settings → About → Back up to ZIP** includes saved data and an available `collection.db` from the configured game folder. It excludes map caches, Songs and score databases. Keep this archive private. To restore manually, close both programs, back up the current data and copy the required files from `PoolDesk/`. Restore `osu/collection.db` separately through the manager.
- The installer reads the saved [stable index](https://github.com/ppy/osu/wiki/Legacy-database-file-structure) and rechecks collection membership after writing. **Downloads** lets you search jobs and filter for **Needs attention**. Open a report and use **Check import** to refresh the saved index status without downloading any maps. JSON diagnostics contain slot labels, IDs, MD5s and outcomes. Review labels before sharing. No game database is uploaded.

### FAQ

**Why does a collection show fewer maps than the installer?** A file may exist in Songs and its MD5 may be listed in the collection while stable has yet to index it. Press F5 in song select, close the game and click **Check import**. If maps remain missing, choose **Prepare .osz** in the report for unchanged PoolDesk folders. Drag the copies into the game, then close stable and recheck. The [official import guide](https://osu.ppy.sh/wiki/en/Beatmap/Packs) explains how stable handles archives. An unavailable index leaves the result unverified.

**Can I repeat a partial installation?** Yes. Select the target in Repair or retry the incomplete job. Existing hashes stay unique. A mirror may only have a different version. Check the report before retrying.

**Can I undo a change?** Open **Downloads → History and rollback**. File deletion requires a separate explicit choice. A conflict with later edits can block rollback. Keep the backups next to `collection.db`.

**Can PoolDesk control my game?** It opens web links and local folders. It does not simulate gameplay input, inject code or modify game memory.

### Building from source

Use Windows x64 and the .NET 10 SDK. Run tests from a clean checkout. Inno Setup 6 is required for Setup.

```powershell
.\test.ps1
.\build.ps1
.\build.ps1 -Installer -Compiler 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

See [release notes](RELEASE-NOTES.md), [test coverage](TEST-REPORT.md) and [third-party notices](THIRD-PARTY-NOTICES.md).

### Credits

Special thanks to **FunOrange** and the osu!Collector team for building and maintaining [osu!Collector](https://osucollector.com/) for the osu! community. You can support their work through the [official desktop app](https://osucollector.com/app).

### Unofficial project

**PoolDesk is an independent, unofficial project. It is not affiliated with ppy, does not represent ppy, and is not an official, endorsed, or sponsored product of ppy, osu!, or any other ppy product or service.**

It is also not an official osu!Collector client and is not affiliated with its developers. The names ppy, osu!, and osu!Collector are used only to identify compatibility and data sources.

### AI disclosure

> Yes, I understand that this project is entirely “vibe-coded”: 100% of PoolDesk's own application code was generated by AI from my prompts. My contribution is the idea, requirements, and feedback. I do not claim to have written the code manually, and I am not hiding the use of AI.

This applies to the application's own code, not to third-party libraries: for example, the **rosu-pp** calculator was developed by its respective authors and is used under their licenses. Checks have been performed, but AI-generated code can still contain mistakes; there is no guarantee that the program is bug-free.

### License and rights

The application's own code is offered under the MIT license to the extent rights can be granted. Third-party components retain their respective licenses, which are included in `LICENSE-rosu-pp-ffi.txt` and the `licenses` folder.

The application license does not cover music, beatmaps, images, trademarks, or external service content. Only download content you have the necessary rights to use, and comply with the relevant services' rules. Neither this license nor the unofficial-project disclaimer guarantees protection from legal claims.

---

## Русский

[English](#english) · [К началу](#pooldesk-250)

Локальная программа для коллекций osu!stable, турнирных маппулов и тренировок. Работает на Windows x64. Portable содержит среду .NET 10 Windows Desktop. Для нативного калькулятора звёзд может понадобиться Microsoft Visual C++ Runtime x64.

**[Скачать PoolDesk для Windows / Download for Windows](https://github.com/abzalzh/PoolDesk/releases/latest)**

[Что изменилось](CHANGELOG.md) · [Проверки и ограничения](TEST-REPORT.md)

![Продолжение турнира, недавние источники, проект и статус osu!stable](docs/screenshots/home-260.png)

## Первый запуск

Распакуй portable ZIP и запусти **PoolDesk.exe** либо воспользуйся установщиком. Через **Настройки → osu!stable** можно выбрать папку с `osu!.exe`. Кнопка **Тема** находится в верхней панели. Доступны системная, светлая, тёмная и фиолетовая темы. В настройках можно отключить анимации меню и фона, сменить язык без перезапуска, зеркала, видео и лимиты кеша.

В **Настройки → О программе** можно включить ежедневную проверку версий. После просмотра изменений скачай Setup прямо из программы и отдельно подтверди его запуск. PoolDesk проверяет адрес, размер и SHA-256 установщика с GitHub. Установщик не заменяет файлы распакованной portable-копии.

В **Настройки → Загрузки** задаётся общий лимит в МиБ/с. Ноль снимает ограничение. **Зеркала** показывает доступность серверов на тестовом наборе. Автовыбор пробует первым зеркало с самым коротким временем ответа. Состав источника osu!Collector может оставаться в памяти до 20 секунд. Между запросами есть пауза.

## Восстановление коллекции

1. Закрой osu!stable. Открой нужный турнир и выбери **Ещё… → Восстановить коллекцию**. Отметь стадии и слот, например NM1. Проверь точное имя старой коллекции. Шаблоны для стадий и слотов настраиваются в разделе osu!stable.
2. Уже распакованные сложности добавятся по MD5. Если нужного файла нет, программа проверит архивы и зеркала. Пользовательские карты сохранятся. **Установить недостающие карты турнира** пополняет Songs без изменения коллекций.
3. Проверь итоговые числа. **В коллекции 8, в osu! 4/8** означает, что четыре сложности отсутствуют в сохранённом индексе игры. В выборе песни нажми F5 и закрой игру. Открой задание в **Загрузках** и нажми **Проверить импорт**. Если карты всё ещё отсутствуют, нажми **Подготовить .osz** и [перетащи копии в игру](https://osu.ppy.sh/wiki/ru/Beatmap/Packs). Подготовка доступна для неизменённых папок из истории PoolDesk. После закрытия игры повтори проверку импорта в отчёте.
4. Для сообщения об ошибке сохрани **Отчёт JSON**. В нём есть названия стадий и слотов, ID, MD5 и результат проверки. Просмотри названия перед отправкой. Полный ZIP с настройками хранится у тебя и содержит личные данные.

![Пример отчёта об импорте на тестовых данных](docs/screenshots/repair-250.png)

## Коллекции и турнирные пулы

На главной одно поле принимает ссылки на турниры и коллекции osu!Collector. При первом запуске видны примеры. Потом их заменят три последних источника. Справа можно продолжить тренировку или открыть последнее задание. Ctrl+L возвращает к полю ссылки. Ctrl+O открывает файл из любого раздела. F10 открывает меню, Esc закрывает его. Ctrl+F ставит курсор в поле поиска на страницах карт, турниров, локальных коллекций и загрузок.

- В разделе **Скачать карты** вставь ссылку на коллекцию и нажми **Открыть**. Затем отфильтруй таблицу по тексту, SR, статусу и наличию. Сортировка доступна по звёздам, BPM и длительности. Отметь сложность щелчком в первой колонке или пробелом. **Выбрать видимые** или Ctrl+A в таблице отмечает карты по текущему фильтру. Выбор сохраняется при смене фильтра. Чтобы проверить список, включи **Только выбранные**. Полная ссылка на сложность osu! ищет точный ID. **Обновить Songs** (в узком окне **Обновить**) перечитывает локальные карты и повторно применяет фильтры без загрузки исходной коллекции. Поиск поддерживает несколько слов и ID карты.
- Внизу можно выбрать существующую коллекцию или ввести новое название. Перед записью программа показывает число выбранных сложностей и наборов, состояние локальных копий и назначение. Установка загружает архив набора, извлекает нужные сложности и записывает их точные MD5. **Сохранить .osz** сохраняет архивы в выбранной папке. Счётчики наличия относятся к видимым строкам. Перед подтверждением видна оценка объёма по наборам, для которых источник указал размер. Если данных не хватает, PoolDesk сообщает об этом.
- **Турниры** позволяют искать по треку, мапперу, сложности и слоту и ограничить таблицу одной группой, например HD. Ctrl и Shift выделяют несколько строк. **Установить…** позволяет выбрать выделение, карты по фильтру или всю стадию. Проверь число карт и название коллекции. Для установки только файлов сними флажок **Добавить в коллекцию**. Меню **Ещё…** содержит загрузку .osz и восстановление коллекции. **Стадии и слоты** собирает несколько слотов по выбранным стадиям. Если не отмечен ни один слот, попадут все слоты отмеченных стадий. Включи **По коллекции на слот**, чтобы разделить NM1, HD1 и другие слоты. Проверь имена и количество в предпросмотре. Каждый результат сохраняется отдельно.
- **Проверить** сверяет всю выбранную стадию с индексом Songs независимо от поиска. В отчёте разделены совпадения MD5, карты без контрольной суммы источника, архивы .osz, другие версии, отсутствующие и неопределённые карты. Можно оставить только проблемные слоты. Проверка не меняет файлы игры и не проверяет аудио или видео.
- **Копировать ссылки** в узком окне находится в меню **Ещё…**. Команда копирует видимые карты в порядке таблицы. Если выделена часть строк, можно выбрать между выделением и всей отфильтрованной таблицей. Каждая строка содержит слот, трек, сложность и ссылку для Discord. Нет ID — вместо ссылки будет пометка. Отчёт по стадии также позволяет скопировать текущий список.
- Выбери строку турнира, чтобы увидеть доступные параметры карты — CS, AR, OD, HP, BPM и длительность. **Параметры карты** открывают подробности расчёта звёзд. Числа без модов и расчёт для слота подписаны отдельно.
- **Файл…** открывает локальный JSON или CSV и экспортирует доступные сложности в JSON. Если перетащить файл на главную или открыть через Ctrl+O, тип определится автоматически. В CSV колонки `stage` или `slot` указывают на турнир. Без них откроется коллекция. CSV в UTF-8 принимает обязательные заголовки `beatmapId,beatmapsetId,title,difficulty` и дополнительные `stage,slot,stars,bpm,length,creator,status,checksum,downloadBytes,cs,ar,od,hp,mode`. Десятичный разделитель — точка. JSON собственного формата хранит версию схемы. Страница турниров также читает сохранённый ответ osu!Collector с полем `rounds`.

![Турнирный экран с выбранной картой и панелью параметров. Демонстрационные данные](docs/screenshots/tournament-260.png)

![Проверка файлов стадии на демонстрационных данных](docs/screenshots/stage-check.png)

Правая кнопка мыши или Shift+F10 открывает действия с картой в таблицах коллекций и турниров. Можно скопировать ID карты или набора, название и ссылку, открыть страницу osu!, добавить сложность в проект или коллекцию. Для найденных файлов доступны папка и прослушивание MP3/WAV из этой папки. Смена страницы останавливает воспроизведение.

В [описании протокола osu!](https://github.com/ppy/osu-api/wiki#osu-url-schema) переход по ID связан с osu!direct и веб-страницей. Надёжно выбрать уже установленную сложность в osu!stable этим способом не удалось подтвердить. Используй ссылку или поиск в игре. PoolDesk не вмешивается в работу клиента.

## Smart Sync

1. Установи стадию с уникальным названием или выбери **Ещё… → Установить весь турнир в одну коллекцию**. После успешной установки PoolDesk сохранит состав. Старые установки 2.3, отдельные слоты и произвольные выделения такого снимка не создают.
2. Повторно открой тот же турнир osu!Collector либо файл по прежнему пути. Нажми **Smart Sync**. В предпросмотре видны стадии, слоты, Beatmap ID, Beatmapset ID и MD5. Изменение названия стадии или слота показывается как удаление и добавление. Без MD5 можно проверить только ID.
3. Подтверди установку изменений. PoolDesk проверит только добавленные, заменённые и изменившиеся сложности, сначала в Songs и локальных архивах. При ошибке загрузки Smart Sync сохранит прежнюю коллекцию. Для повторного сравнения открой источник снова.

Устаревшие записи по умолчанию остаются. Удаление из коллекции требует отдельной отметки и подтверждения списка MD5. Оно доступно только для записей, добавленных PoolDesk. Личные дополнения, файлы Songs и тренировочные попытки сохраняются. Для отката открой **Загрузки → История и откат**. Если база уже изменилась, проверь её в менеджере.

![Сравнение двух версий маппула](docs/screenshots/smart-sync.png)

## Менеджер коллекций

Флажок **Только без файла** оставляет записи, для которых в индексе Songs не нашлось соответствующего MD5. Двойной щелчок или Enter показывает путь, ID, MD5 и все коллекции, куда входит сложность.

Обновление перечитывает `collection.db` и индексирует Songs. Слева находятся коллекции, справа — сложности, локальные имена файлов, ID и MD5. Команда **Ещё…** позволяет добавить локальную сложность, убрать записи, копировать или перемещать их, объединять, дублировать и удалять коллекции. Поиск доступен в обеих панелях. Изменение состава коллекции сохраняет файлы карт на диске.

Экспорт отдельной коллекции и резервная копия всех коллекций создают новый файл в двоичном формате stable. Импорт объединяет записи, восстановление заменяет содержимое базы после подтверждения. Перед записью закрой osu!stable. PoolDesk сверяет предварительно прочитанную версию и создаёт резервную копию рядом с существующей базой.

## Загрузки и восстановление

Выбери строку задания перед паузой или отменой. Ожидающее задание можно отменить отдельно от активного. Повтор создаёт новую запись с собственным отчётом. После перезапуска незавершённые задания доступны для ручного повтора.

Страница **Загрузки** показывает прогресс, скорость и оставшееся время, если известен объём. Повторная установка перечитывает Songs. Архив в Songs не считается установленной картой. Если проверка проходит, PoolDesk распакует подходящий архив без повторного скачивания. Исходный файл сохраняется. При наличии MD5 источника подмена другой версией исключена. Отмена после извлечения может оставить готовые папки. **Подробности** показывает число таких папок, ошибки и состояние записи коллекции.

В **Загрузках** можно найти задание по названию, стадии или коллекции. Фильтр **Требуют внимания** оставляет задания, где нужен импорт, повтор или разбор ошибки. **История и откат** удаляет записи этой установки. Удаление принадлежащих программе неизменённых папок включается отдельно. Изменённую после установки коллекцию нужно проверить вручную. При аварийном завершении в каталоге `.pooldesk-staging` могут остаться временные файлы. Они исключены из индекса. Сохраняй резервные копии, если коллекции также редактируются другими программами.

## Solo и Team

В разделе **Тренировки** выбери ручную попытку и нажми Enter или **Исправить**. Удаление потребует подтверждения. Результаты из scores.db и osu! API доступны только для чтения. В узком окне дополнительные команды собраны в **Ещё…**.

Открой **Тренировки → Таблица**. Выбери систему подсчёта и моды. Двойной щелчок по ячейке открывает ввод попытки для конкретного игрока и слота. Доступны лучший счёт, медианы счёта, точности и промахов, число попыток и график. Звезда отмечает лучший показатель в строке. Рекомендация состава учитывает медиану счёта и размер команды. В скобках указано количество попыток. Сумма появляется только для полного состава. Для FM и нестандартных слотов выбери точные моды. Текущий показатель можно выгрузить в CSV.

![Сравнение результатов игроков](docs/screenshots/team-ru-250.png)

В плане тренировок сначала показаны карты с высоким назначенным приоритетом. При равном приоритете выше попадают карты с меньшим числом попыток. В Solo учитываются результаты выбранного игрока, в Team — всей команды. Фильтр **На тренировку** оставляет активные слоты без попыток, с малым количеством данных или с высоким разбросом точности. Можно выбрать каждую причину отдельно. «Мало данных» означает, что ни одна сопоставимая группа не набрала первый порог проекта. Для «Высокого разброса» достаточно одной группы, достигшей второго порога и превысившей предел MAD. Попытки разных игроков, профилей, правил и модов при расчёте разброса не смешиваются. Если файл проекта изменился после открытия, можно экспортировать свои правки или перечитать сохранённую версию. Предыдущая сохранённая версия хранится рядом с проектом в файле `.json.bak`.

Создай проект и импортируй открытый маппул, ссылку, CSV или JSON. Для каждой попытки доступны игрок, карта, профиль подсчёта, моды, дата, score, accuracy, combo, промахи и заметка. Кнопка **План карты** задаёт приоритет, pick/ban и комментарий. В разделе команды можно выбрать состав на карту, формат, роль, готовность и доступность. **План тренировок** сводит слоты и приоритеты в одну таблицу.

Медиана, лучший результат, MAD, медианные промахи и точность вычисляются отдельно для сопоставимых групп игрока, карты, правил, модов и профиля подсчёта. ΔAcc сравнивает медианы последних трёх попыток с предыдущими тремя в процентных пунктах. При меньшей выборке отображается прочерк. История версий сохраняет добавленные и выведенные из пула слоты. Старые попытки остаются в проекте. JSON-пакет можно передать другому игроку и импортировать как отдельную копию.

P90 промахов показывает верхнюю часть распределения методом ближайшего ранга. Метка стабильности описывает разброс точности игрока в одной группе. По умолчанию до трёх попыток данных мало, от трёх до семи вывод предварительный. С восьми попыток метка «Стабильно» означает медианное абсолютное отклонение точности не выше 0,75 процентного пункта. Во всех остальных случаях этой группы отображается «Высокий разброс». Пороги сохраняются отдельно для проекта через **Файл проекта → Пороги статистики**.

Опциональная кнопка **osu! API…** использует публичный OAuth-доступ собственной зарегистрированной программы пользователя. Client ID и Client Secret вводятся для сеанса, токен хранится в памяти. При ручном запуске PoolDesk запрашивает до 100 недавних успешных публичных результатов osu!standard выбранного игрока и предлагает добавить новые результаты для открытой карты. Стабильный legacy score отделён от стандартизированного lazer score. Ошибка сети сохраняет ручную историю. [Документация osu! API](https://osu.ppy.sh/docs/)

### Локальные результаты

Открой проект и выбери участника. Нажми **scores.db…**, выбери ник из локальной базы и проверь назначение в заголовке окна. Попытки добавятся после подтверждения. Для чтения используется временная копия. Если клиент удерживает файл, закрой его и повтори импорт.

Импорт ограничен osu!standard и активными слотами с однозначным совпадением MD5. Если старый проект не содержит MD5, импортируй обновлённый пул с контрольными суммами. История прежних версий останется в архивных слотах. Неоднозначные результаты, повторные записи из scores.db и неподдерживаемые моды пропускаются. Stable ScoreV1, Stable ScoreV2 и osu!lazer считаются раздельно. Ограничения версии и формата описаны в [отчёте](TEST-REPORT.md#local-scores).

![Подтверждение локальных результатов в тренировочном проекте](docs/screenshots/scores-preview.png)

## Данные, сборка и тесты

**Настройки → О программе → Резервная копия ZIP** сохраняет настройки, источники, проекты, задания, историю, журналы и доступную collection.db из указанной папки игры. Карты, кеши и базы результатов в ZIP не входят. Для восстановления закрой обе программы, сделай копию текущих данных, перенеси нужные файлы из каталога PoolDesk в архиве. Базу коллекций восстанови отдельно в менеджере.

Настройки, тренировочные проекты, история и кеш находятся в `%LOCALAPPDATA%\PoolDesk`. Логи и диагностическую сводку можно открыть из настроек. Перед копированием сводки программа показывает её текст. Результаты локальных проверок и границы покрытия приведены в `TEST-REPORT.md`.

```powershell
.\test.ps1
.\build.ps1
.\build.ps1 -Installer -Compiler 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

Сборка требует .NET 10 SDK. Версия задаётся в `Directory.Build.props`. Для отдельного сетевого теста укажи новый пустой каталог, например `dotnet run --project tests/PoolDesk.Tests.csproj -c Release -- C:\Temp\PoolDesk-live-01 --live`. Он скачивает один набор в указанную тестовую папку.

### Благодарности

Спасибо **FunOrange** и команде [osu!Collector](https://osucollector.com/) за создание и поддержку сервиса для сообщества osu!. Поддержать разработчиков можно через [официальное приложение](https://osucollector.com/app).

### Неофициальный проект

**PoolDesk — независимый, неофициальный проект. Он не связан с ppy, не представляет компанию ppy и не является официальным, одобренным или спонсируемым продуктом ppy, osu! либо любого другого продукта или сервиса ppy.**

Проект также не является официальным клиентом osu!Collector и не связан с его разработчиками. Названия ppy, osu! и osu!Collector используются только для обозначения совместимости и источников данных.

### Об использовании ИИ

> Да, я понимаю, что этот проект полностью «свайбкоджен»: собственный код PoolDesk на 100% сгенерирован нейросетью по моим запросам. Мой вклад — идея, требования и обратная связь. Я не выдаю этот код за написанный мной вручную и не скрываю использование ИИ.

Это относится к собственному коду приложения, а не к сторонним библиотекам: например, калькулятор **rosu-pp** разработан его авторами и используется на условиях их лицензий. Проверки проводились, но AI-сгенерированный код всё равно может содержать ошибки; гарантии отсутствия багов нет.

### Лицензия и права

Собственный код предоставляется по лицензии MIT в пределах прав, которые могут быть предоставлены. Сторонние компоненты сохраняют свои лицензии — они находятся в `LICENSE-rosu-pp-ffi.txt` и папке `licenses`.

Лицензия программы не распространяется на музыку, карты, изображения, товарные знаки или содержимое внешних сервисов. Скачивай только материалы, на использование которых у тебя есть необходимые права, и соблюдай правила соответствующих сервисов. Ни эта лицензия, ни пометка о неофициальности не гарантируют отсутствия юридических претензий.

---

## Third-party projects / Сторонние проекты

- [osu!Collector](https://osucollector.com/)
- [rosu-pp](https://github.com/MaxOhn/rosu-pp)
- [rosu-pp-ffi 0.1.3](https://github.com/MaxOhn/rosu-pp-ffi/releases/tag/0.1.3)

Bundled `rosu_pp_ffi.dll` SHA-256:  
`cd7e7bba27673f599554575ce06480e9f1c3822c61849f126fde449e9866cab4`
