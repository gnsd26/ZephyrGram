# ZephyrGram для Android и Windows 0.2.13 Preview 4

За основу взяты оригинальный Android 0.2.10 на базе Telegram 13.2.1, Android 0.2.11, исходники обеих платформ и журналы релизов. Сравнение охватывает основные пользовательские сценарии. Android на устройстве не запускался. Наличие класса в APK не подтверждает его поведение.

## Что изменилось после Preview 3

| Сценарий | Android | Windows Preview 4 |
|---|---|---|
| Прокси | [Список](../TMessagesProj/src/main/java/org/telegram/ui/ProxyListActivity.java), [редактор](../TMessagesProj/src/main/java/org/telegram/ui/ProxySettingsActivity.java), [ротация](../TMessagesProj/src/main/java/org/telegram/messenger/ProxyRotationController.java) | [Автоподбор для России](Proxy.cs), [ручная настройка](ProxyPanel.cs), MTProto и SOCKS5, проверка, переключение и удаление. Ротация по доступности только в автоматическом режиме. Интервал вручную не задаётся. |
| Аккаунты | Быстрое переключение | [Локальные профили](Accounts.cs) с перезапуском. Активен один профиль, фоновых уведомлений других аккаунтов нет. |
| Отправка | Тихая и отложенная отправка | [Правый щелчок по отправке](Scheduled.cs) для текста, перенос времени, удаление и немедленная отправка. Планирование вложений и повторов не добавлено. |
| Оформление | [Темы](../TMessagesProj/src/main/java/org/telegram/ui/ThemeActivity.java) и [обои](../TMessagesProj/src/main/java/org/telegram/ui/WallpapersListActivity.java) | [Предпросмотр](SettingsPanel.cs), палитры, узор, фото, размер текста и скругление. Сохранены две колонки и светлая тема. Нет полного редактора тем. |

## Что остаётся

- **Связь и медиа.** [Звонки](Calls.cs) только голосовые один на один. Нет видеозвонков, групповых вызовов, записи с камеры и просмотра одноразовых медиа. Нужна проверка на двух устройствах для звонков, [секретных чатов](SecretChats.cs) и голосовых.
- **Призрак.** В [Windows](Zephyr.cs) есть четыре ограничения и ручное прочтение. Активность могут выдать реакции, ответы и другие сеансы. Поведение [настроек Android](../TMessagesProj/src/main/java/org/telegram/ui/ZephyrGhostSettingsActivity.java) и Windows на реальном аккаунте не сравнивалось.
- **Расширения.** [Магазин Windows](DesktopStore.cs) использует Jint и отдельный подписанный каталог. [Python-плагины Android](../TMessagesProj/src/main/java/org/telegram/messenger/zephyr/plugins/PluginRuntime.java) напрямую не загружаются.
- **Обновления.** В отличие от [Android](../TMessagesProj/src/main/java/org/telegram/messenger/zephyr/ZephyrUpdater.java) установка EXE выполняется вручную со страницы релиза.

## Проверка APK и история ZephyrGram

В [оригинальном APK 0.2.10](https://github.com/gnsd26/ZephyrGram/releases/tag/v0.2.10) и [APK 0.2.11](https://github.com/gnsd26/ZephyrGram/releases/tag/v0.2.11) по 6377 ZIP-записей и четыре DEX-файла. В обоих найдены строки имён `ZephyrGhost`, `ZephyrMemoryClient`, `ZephyrAiClient`, `ZephyrAutoReplyStore`, `PluginRuntime`, `ZephyrUpdater` и `ProxyListActivity`. Строка `ProxyRotationController` не найдена в обоих: ротация подтверждена исходниками Android, но её наличие именно в этих APK не установлено. Наличие имён в DEX не доказывает доступность функции, её реализацию или идентичность версий.

Сводный журнал [приложения](https://github.com/gnsd26/ZephyrGram/releases) и [плагинов](https://github.com/gnsd26/ZephyrGram-Plugins/releases) различает выпуски приложения и отдельно версионируемый плагин `ai_autoreply`; нельзя считать каждую позднюю возможность плагина встроенной в APK. В журнале 0.2.10 указан переход на Telegram 13.2.1, а 0.2.2 — память автоответчика Neon для отдельного чата с переносом сохранённого итога. Desktop поддерживает сервер памяти Android и отдельное зашифрованное хранилище в «Избранном», но совместимость конкретных версий сервера и сценариев требует проверки ([README](README.md), [MemoryTransport.cs](MemoryTransport.cs)).

Журнал Android-плагина описывает настройки фото и транскрибации на чат, кадры видео и кружков, память стиля и быстрые действия в шапке; Desktop документирует фото, голос и правила чата, но эквивалент остальных возможностей не подтверждён ([AutoReply.cs](AutoReply.cs), [AiPanel.cs](AiPanel.cs)). Отдельно сопоставить экранные настройки, совместимость сервера и перенос памяти на тестовых аккаунтах. Описания плагина в журнале не подтверждают, что он установлен в проверенных APK.
