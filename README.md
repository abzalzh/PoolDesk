# PoolDesk 2.4.0

[![GitGem](https://gitgem.org/api/badge/github/abzalzh/PoolDesk.svg)](https://gitgem.org/github/abzalzh/PoolDesk)

Локальная программа для коллекций osu!stable, турнирных маппулов и тренировок. Работает на Windows x64. Portable содержит среду .NET 10 Windows Desktop. Для нативного калькулятора звёзд может понадобиться Microsoft Visual C++ Runtime x64.

**[Скачать PoolDesk для Windows / Download for Windows](https://github.com/abzalzh/PoolDesk/releases/latest)**

[English](#english) · [Что изменилось](CHANGELOG.md) · [Проверки и ограничения](TEST-REPORT.md)

![Продолжение турнира, недавние источники, проект и статус osu!stable](docs/screenshots/home-2.4.png)

## Первый запуск

Распакуй portable ZIP и запусти **PoolDesk.exe** либо воспользуйся установщиком. Через **☰ → Настройки → osu!stable** можно выбрать папку с `osu!.exe`. Кнопка **Тема** находится в верхней панели. Доступны системная, светлая, тёмная и фиолетовая темы. В настройках можно отключить треугольники и движение, сменить язык без перезапуска, зеркала, видео и лимиты кеша.

## Коллекции и турнирные пулы

На главной открываются три последних источника osu!Collector, последний изменённый тренировочный проект и последнее задание загрузки. F10 открывает меню, Esc закрывает его. Ctrl+F переводит фокус в поиск на страницах коллекций и турниров.

- **Скачать коллекцию** открывает ссылку osu!Collector. В поле уже есть пример Aim Control/Tech/Alt/Read. Нажми **Открыть**, отфильтруй таблицу по тексту, SR, статусу и наличию. Сортировка доступна по звёздам, BPM и длительности. Отметь сложность щелчком в первой колонке или пробелом. **Выбрать видимые** применяет текущий фильтр. Выбор сохраняется при смене фильтра. **Обновить Songs** перечитывает локальные карты и повторно применяет фильтры без загрузки исходной коллекции. Поиск поддерживает несколько слов и ID карты.
- Внизу можно выбрать существующую коллекцию или ввести новое название. Перед записью программа показывает число выбранных сложностей и наборов, состояние локальных копий и назначение. Установка загружает архив набора, извлекает нужные сложности и записывает их точные MD5. **Сохранить .osz** сохраняет архивы в выбранной папке. Счётчики наличия относятся к видимым строкам. Перед подтверждением видна оценка объёма по наборам, для которых источник указал размер. Если данных не хватает, PoolDesk сообщает об этом.
- **Турнирные пулы** позволяют искать по треку, мапперу, сложности и слоту и ограничить таблицу одной группой, например HD. Ctrl и Shift выделяют несколько строк. Через **Действия…** можно установить выделение или скачать выбранные архивы либо всю стадию. **Установить слот** собирает выбранный слот из всех стадий. Название коллекции можно изменить перед установкой.
- **Проверить стадию** сверяет всю выбранную стадию с индексом Songs независимо от поиска. В отчёте разделены совпадения MD5, карты без контрольной суммы источника, архивы .osz, другие версии, отсутствующие и неопределённые карты. Можно оставить только проблемные слоты. Проверка не меняет файлы игры и не проверяет аудио или видео.
- **Скопировать ссылки** копирует видимые карты в порядке таблицы. Если выделена часть строк, можно выбрать между выделением и всей отфильтрованной таблицей. Каждая строка содержит слот, трек, сложность и ссылку для Discord. Нет ID — вместо ссылки будет пометка. Отчёт по стадии также позволяет скопировать текущий список.
- Выбери строку турнира, чтобы увидеть доступные параметры карты — CS, AR, OD, HP, BPM и длительность. **Параметры карты** открывают подробности расчёта звёзд. Числа без модов и расчёт для слота подписаны отдельно.
- **Файл…** открывает локальный JSON или CSV и экспортирует доступные сложности в JSON. Можно перетащить файл на страницу. CSV в UTF-8 принимает обязательные заголовки `beatmapId,beatmapsetId,title,difficulty` и дополнительные `stage,slot,stars,bpm,length,creator,status,checksum,downloadBytes`. Десятичный разделитель — точка. JSON собственного формата хранит версию схемы. Страница турниров также читает сохранённый ответ osu!Collector с полем `rounds`.

![Турнирный экран с выбранной картой и панелью параметров. Демонстрационные данные](docs/screenshots/tournament-current.png)

![Проверка файлов стадии на демонстрационных данных](docs/screenshots/stage-check.png)

Правая кнопка мыши или Shift+F10 открывает действия с картой в таблицах коллекций и турниров. Можно скопировать ID карты или набора, название и ссылку, открыть страницу osu!, добавить сложность в проект или коллекцию. Для найденных файлов доступны папка и прослушивание MP3/WAV из этой папки. Смена страницы останавливает воспроизведение.

В [описании протокола osu!](https://github.com/ppy/osu-api/wiki#osu-url-schema) переход по ID связан с osu!direct и веб-страницей. Надёжно выбрать уже установленную сложность в osu!stable этим способом не удалось подтвердить. Используй ссылку или поиск в игре. PoolDesk не вмешивается в работу клиента.

## Smart Sync

1. Установи стадию с уникальным названием или выбери **Действия… → Установить весь турнир в одну коллекцию**. После успешной установки PoolDesk сохранит состав. Старые установки 2.3, отдельные слоты и произвольные выделения такого снимка не создают.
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

**История и откат** удаляет записи этой установки. Удаление принадлежащих программе неизменённых папок включается отдельно. Изменённую после установки коллекцию нужно проверить вручную. При аварийном завершении в каталоге `.pooldesk-staging` могут остаться временные файлы. Они исключены из индекса. Сохраняй резервные копии, если коллекции также редактируются другими программами.

## Solo и Team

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

Настройки, тренировочные проекты, история и кеш находятся в `%LOCALAPPDATA%\PoolDesk`. Логи и диагностическую сводку можно открыть из настроек. Перед копированием сводки программа показывает её текст. Результаты локальных проверок и границы покрытия приведены в `TEST-REPORT.md`.

```powershell
.\test.ps1
.\build.ps1
.\build.ps1 -Installer -Compiler 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

Сборка требует .NET 10 SDK. Версия задаётся в `Directory.Build.props`. Для отдельного сетевого теста укажи новый пустой каталог, например `dotnet run --project tests/PoolDesk.Tests.csproj -c Release -- C:\Temp\PoolDesk-live-01 --live`. Он скачивает один набор в указанную тестовую папку.

## English

Home reopens recent sources, the most recently edited practice project and the latest download job. Search a tournament with **Ctrl+F**, narrow it to a slot group, then choose **Actions** to work with your selection. **Check stage** scans the entire stage against Songs and distinguishes MD5 matches, ID-only matches, archives and problems. **Copy links** copies selected or visible rows in stage order for Discord. In Collection manager, **Missing files only** finds entries absent from the local index. In Practice planner, **Unplayed only** uses the selected player in Solo and the entire roster in Team. **Practice queue** shows unplayed slots, slots without enough comparable attempts and those with high accuracy spread under your project thresholds. Retried jobs have their own receipts.

Extract the portable ZIP and launch **PoolDesk.exe**, or run Setup on Windows x64. Choose English under **Settings → Appearance** and save. The current workspace, search and checked difficulties stay open. Use **Download collection** to filter and check individual difficulties, **Tournament pools** for stages and cross-stage slots, **Collection manager** to edit stable collections and **Training sheets** for local solo/team projects. **Downloads** provides progress, pause, retry, receipts and rollback. Save your stable database before using multiple editors. Application packages include runtime and component notices. Build and test commands are listed above.

Right-click a difficulty or use Shift+F10 to copy IDs, the title or a link, open osu! or the local folder, play an adjacent MP3/WAV, add to a collection or assign it to a practice project. An unimported .osz is an archive. PoolDesk verifies and reuses matching local archives and checks the source MD5 when available. An ID-only match cannot prove a revision.

**Smart Sync** saves a snapshot after installing a complete named stage or all stages. Open the same osu!Collector tournament or local path again to preview stage, slot, ID, set and MD5 changes. Only changed difficulties enter the queue. Removal of obsolete PoolDesk entries is off by default and requires confirmation. Local files and practice history stay intact. Use **Downloads → History and rollback** to undo. There is no snapshot for a 2.3 installation until you install the full stage or tournament with this version.

**Training sheets → scores.db…** reads a temporary copy. Pick a local player and check the target project member before confirming. The importer accepts unambiguous osu!standard MD5 matches only. ScoreV1, ScoreV2 and lazer remain separate. Old, damaged and unknown layouts are rejected. See the [compatibility notes](TEST-REPORT.md#local-scores).

![Tournament workspace in English](docs/screenshots/en.png)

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

## Third-party projects / Сторонние проекты

- [osu!Collector](https://osucollector.com/)
- [rosu-pp](https://github.com/MaxOhn/rosu-pp)
- [rosu-pp-ffi 0.1.3](https://github.com/MaxOhn/rosu-pp-ffi/releases/tag/0.1.3)

Bundled `rosu_pp_ffi.dll` SHA-256:  
`cd7e7bba27673f599554575ce06480e9f1c3822c61849f126fde449e9866cab4`
