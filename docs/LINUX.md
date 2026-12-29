# Lumen on Linux · Keeping your journal

[По-русски](#ru) · [Back to downloads](../README.md#downloads)

Starting with 2.0.1, Lumen creates its data directory even on a new account. You can start the app from a different directory without switching journals. Its normal location is `$XDG_DATA_HOME/Lumen` if XDG_DATA_HOME is an absolute path, or `$HOME/.local/share/Lumen` otherwise.

**Before upgrading**, make a backup in **Settings → Save backup**. If the system data directory already existed, your files stay in place. Keep a 1.x JSON backup private. Store the password for a 2.0 backup separately.

### If only the examples appear after an upgrade

Earlier builds could use `Lumen/` under the directory you started the process from when the system data directory was missing. A different working directory could make the journal appear empty. 2.0.1 never automatically opens a journal it finds in a launch directory.

1. Pause sync and close all copies of Lumen. Keep the original app folder and all existing data. Save a private copy of each relevant folder before you make changes. The folder containing `ledger.json` may also hold `vault.key`, family data and device keys. Never share it or mix files from different installations.
2. If you have a personal backup, open **Settings → Import backup** in the new version. Review the confirmation before merging. A backup includes personal records and the profile. It does not contain device keys, the shopping list or the family budget.
3. If you only have the original data folder, work on a **private copy**. Put the copied folder at `Lumen` inside a separate, otherwise empty directory you own. Run the new binary from a trusted download with that directory as the data root. For example, with `$HOME/lumen-recovery/Lumen/ledger.json` in the copy, run this from the new extracted package's parent folder.

```sh
XDG_DATA_HOME="$HOME/lumen-recovery" ./Lumen/Lumen
```

This changes the path for that one process. Keep the network disconnected while checking the copy. A protected journal still needs its original PIN or password. Check recent transactions, family records and totals. Save a new encrypted backup, close the app and then import it in your usual profile. For family settings and pairings you can keep using the complete recovered profile with the same data root. Never run two copies with the same device identity at once.

<a id="ru"></a>

## Как сохранить журнал в Linux

В версии 2.0.1 Люмен создаёт папку данных даже в новом профиле. Если переменная `XDG_DATA_HOME` содержит абсолютный путь, журнал хранится в `$XDG_DATA_HOME/Lumen`. По умолчанию это `$HOME/.local/share/Lumen`. Место запуска программы больше не влияет на выбор журнала.

**Перед обновлением** выберите **Настройки → Сохранить копию**. JSON из 1.x читается без пароля. Пароль от копии 2.0 храните отдельно. Если системная папка данных уже существовала, файлы останутся на прежнем месте.

### Если после обновления появились только примеры

В ранних сборках при отсутствии системной папки журнал мог попасть в каталог `Lumen` внутри папки, из которой запускали процесс. Если запустить программу из другого места, записи могут быть не видны. Версия 2.0.1 не открывает файлы из папки запуска автоматически.

1. Приостановите синхронизацию и закройте все экземпляры приложения. Сохраните старую папку программы. Сделайте отдельные копии папок, где есть `ledger.json`. Рядом могут находиться `vault.key`, семейные данные и ключи устройств. Держите их в тайне. Не смешивайте файлы разных установок.
2. Если есть резервная копия, откройте в новой версии **Настройки → Загрузить копию**. Прочитайте подтверждение перед объединением. В копию входят личные записи и профиль. В ней нет ключей устройств, списка покупок и семейного бюджета.
3. Если осталась только исходная папка с данными, работайте с её **копией**. В отдельной пустой папке с доступом только для вас разместите копию под именем `Lumen`. Например, если файл лежит в `$HOME/lumen-recovery/Lumen/ledger.json`, выполните [команду выше](#if-only-the-examples-appear-after-an-upgrade) из каталога, в котором распаковали новую версию. Укажите путь к проверенному исполняемому файлу из новой версии.

Команда задаёт папку только для одного запуска. На время проверки отключите сеть. Защищённый журнал потребует прежний PIN или пароль. Сверьте последние операции, семейные данные и суммы. Создайте зашифрованную копию, закройте приложение и импортируйте копию в обычном профиле. Чтобы сохранить семейные настройки и подключения, можно продолжать пользоваться целым восстановленным профилем с тем же путём. Не запускайте одновременно две копии с одинаковыми ключами устройства.
