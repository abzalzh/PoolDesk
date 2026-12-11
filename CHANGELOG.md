# 2.3.0 — 2026-12-11

- Главная открывает недавние коллекции и турниры, последний тренировочный проект и историю загрузок. В широком окне разделы доступны через боковую панель.
- Поиск и группы слотов в турнирной таблице. Выбор карты показывает параметры и подробности расчёта звёзд. Настройки, списки и выбранные строки используют цвета текущей темы.
- Менеджер коллекций находит отсутствующие файлы и показывает, какие коллекции используют карту.
- План тренировок учитывает приоритет и число попыток игрока или команды. Сохранение проверяет изменения на диске и оставляет предыдущую версию проекта.
- Отмена применяется к выбранному заданию. Повтор сохраняет первоначальный отчёт. Ошибка загрузки нового источника сохраняет текущую коллекцию и выделение.

# PoolDesk 2.0.0-preview.1

Локальная предварительная сборка от 1 декабря 2026 года. Основа — PoolDesk 1.1.2. Windows Forms переведён на .NET 10 LTS.

- Новый главный экран по эскизам, меню с затемнением, четыре варианта темы и настройки по разделам.
- Раздельные сценарии обычной коллекции и турнира. Выбор сложности, импорт и экспорт файлов, фильтры и сортировка.
- Менеджер коллекций stable, резервные копии, восстановление и проверка конкурентных изменений.
- Локальные Solo/Team-проекты, тренировки, история версий, составы, доступность, pick/ban и перенос проектов.
- Очередь и история загрузок, отчёты об отмене, выборочный повтор, контроль входных данных и нативной библиотеки.

Подробности запуска находятся в README.md. Проверки и известные ограничения перечислены в TEST-REPORT.md.

# 1.1.2 — 2026-11-26

- Установка выбранного слота из всех стадий пула.
- Редактируемое название общей коллекции перед установкой.

# Changelog

## 1.1.1.0

- Versioned shortcut icon and optional beatmap video downloads (off by default).

## 1.1.0

- Recent pools, single-slot installation, crash logs and redesigned settings menu.
- Updated icon, window controls, link placeholder and button contrast.

## 1.0.0 — 2026-11-25

First release in the public 1.x version line. Earlier 2.x packages were development prototypes.

- .NET 8 self-contained Windows x64 app, solution/project files and installer.
- Fixed conflicting native frame; dark custom title bar, thin grid scrollbar, DPI-aware text.
- RU/EN UI, themes, settings and completion/error sounds.
- Modded and base star ratings, map metadata and unresolved-slot links.
- Game folder detection, remembered choice, local map index and MD5-aware skips.
- Three parallel downloads by default, mirror fallback, retries, pause/resume and cancellation.
- Per-install logs, diagnostics, history and ownership-aware rollback.
- Atomic collection writes, rotating backups, running-game guard and conflict detection.
- Offline regression suite, CI, SHA-256 checksums, issue templates and licensing notices.
