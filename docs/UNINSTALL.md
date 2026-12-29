# Uninstall Lumen

[По-русски](#ru) · [Privacy](PRIVACY.md)

**Back up first.** Export an encrypted backup in Settings and keep its password separately. Disconnect personal sync, leave the family or remove guests and stop sharing. If you own a remote journal, use its removal option before disconnecting if you want to delete that copy. Removing this app does not erase backups, calendar exports, other devices or a separately deployed relay.

- **Windows, portable EXE.** Turn off launch at sign-in in Settings → App and updates if enabled. This removes the startup entry that points to this copy. Exit the app, including the tray, and delete the downloaded EXE and any shortcuts you created. Check Windows Firewall for rules for that exact file and remove unused exceptions. Local records stay in `%LOCALAPPDATA%\Lumen`. Other standalone copies under the same Windows account use this folder.
- **Microsoft Store build.** To withdraw consent without deleting records, use Settings → App and updates → Withdraw consent and exit. To remove the app, use Windows Settings → Apps → Installed apps → Lumen → Uninstall. To erase local state while keeping the app, choose Advanced options → Reset if available. The packaged build uses its own `LocalState\Lumen`. Save a backup before uninstalling or resetting.
- **macOS.** Quit Lumen and move Lumen.app to the Trash. The profile is normally in `~/Library/Application Support/Lumen`.
- **Linux.** Quit the app and remove the extracted application folder. The profile is normally `$XDG_DATA_HOME/Lumen` or `~/.local/share/Lumen`. Check [older installations](LINUX.md) before removing a directory.
- **Android and iOS.** Use the system's uninstall or delete app command. Save an encrypted backup first. Offloading an iOS app can keep its data.

Only delete a standalone profile after checking its exact path, closing all copies and verifying your backup. Removing the encryption key can permanently prevent access to the journal. Keep exported files separate from the profile.

<a id="ru"></a>

## Удаление Люмена

Сначала сохраните зашифрованную копию в настройках и проверьте, что помните пароль. Отключите личную синхронизацию, выйдите из семьи или отзовите приглашения. Если вы владелец удалённого журнала и хотите стереть его, сделайте это до отключения. Копии, экспорт в календарь, данные других устройств и отдельный сервер сохраняются независимо.

- **Windows, EXE.** Если включали автозапуск, выключите его в разделе «Настройки → Приложение и обновления». Закройте Люмен, включая значок в трее. Удалите EXE и созданные ярлыки. Проверьте правила брандмауэра для этого файла и уберите лишние разрешения. В папке `%LOCALAPPDATA%\Lumen` остаётся общий профиль всех обычных копий этой учётной записи.
- **Microsoft Store.** Для отзыва согласия выберите «Настройки → Приложение и обновления → Отозвать согласие и выйти». Журнал останется на диске. Для удаления откройте «Параметры Windows → Приложения → Установленные приложения → Lumen → Удалить». Для очистки данных можно использовать «Дополнительные параметры → Сброс», если эта функция доступна. У пакета свой профиль `LocalState\Lumen`.
- **macOS.** Закройте Люмен и перенесите Lumen.app в корзину. Профиль обычно хранится в `~/Library/Application Support/Lumen`.
- **Linux.** Закройте приложение и удалите папку программы. Профиль обычно хранится в `$XDG_DATA_HOME/Lumen` или `~/.local/share/Lumen`. Сначала проверьте [путь старой установки](LINUX.md#ru).
- **Телефоны.** Выберите системную команду удаления приложения. При выгрузке приложения на iPhone его данные могут сохраниться.

Удаляйте локальный профиль только после проверки пути и сохранённой копии. Удаление ключа может навсегда закрыть доступ к записям.
