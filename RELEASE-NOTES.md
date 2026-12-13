# PoolDesk 2.5.0 · Windows x64

[English](#english) · [Русский](#русский) · [README](README.md) · [Test report](TEST-REPORT.md)

## English

### Repair a partial pool

Close osu!stable, reopen a tournament and choose **Actions → Repair collection**. Pick the exact collection and the slots you want to restore. PoolDesk checks local files, links existing difficulties and downloads missing revisions where available. It reads the saved collection back and checks the stable index.

If the report says **Waiting for osu! import**, open song select and press F5. For unchanged PoolDesk folders, **Downloads → Details → Prepare .osz** makes separate import copies. Drag them into stable if needed. Close the game before checking again. A matching MD5 in the index does not test audio or playability.

### Also in this version

- Select rounds and slots together, split collections by slot, check a whole tournament and download missing files only.
- Compare your roster in **Training sheets → Team sheet**. Double-click a cell to add a run. View five metrics, a score graph, a median-based lineup and CSV export.
- Back up saved data as a ZIP, check mirrors, cap aggregate transfer speed and export an individual job report. Drop CSV and JSON files on the main window.
- Check for a stable update, review the notes, download Setup and verify it before choosing when to run it. Portable users can keep using ZIP builds. Daily checks are optional.

Back up before upgrading. Install Setup over the previous installation or extract the full portable ZIP into a new directory. Existing user data stays under %LOCALAPPDATA%\PoolDesk. No changes to the project format are required. The release files are unsigned unless the distributor explicitly signs them. Compare their SHA-256 with the manifest from the same build.

## Русский

Закрой игру и выбери **Турнирные пулы → Действия… → Восстановить коллекцию**. Укажи точное имя старой коллекции, стадии и слоты. После записи PoolDesk сверит коллекцию и индекс игры. Если нужен импорт, нажми F5 на выборе песни. Для неизменённых папок PoolDesk можно подготовить копии .osz через **Загрузки → Подробности**, затем перетащить в игру. После закрытия клиента проверь турнир ещё раз.

В **Стадии и слоты** выбирай несколько раундов и разделяй карты по коллекциям. В тренировках открой **Таблица**, чтобы сравнить игроков, добавить попытку двойным щелчком и выгрузить результаты в CSV. В настройках появились резервная копия ZIP, тест зеркал, ограничение суммарной скорости и загрузка обновлений прямо в приложении.

Перед обновлением сохрани копию данных. Запусти Setup или распакуй portable в новую папку. Профиль, проекты, история и коллекции сохраняются. Установка свежей версии поверх portable запускает обычный установщик Windows. Проверка обновлений видит только опубликованные стабильные выпуски.

Спасибо **FunOrange** и команде [osu!Collector](https://osucollector.com/) за поддержку сервиса. PoolDesk остаётся независимым неофициальным проектом. [Уведомления об ИИ, лицензиях и статусе проекта](README.md#неофициальный-проект).
