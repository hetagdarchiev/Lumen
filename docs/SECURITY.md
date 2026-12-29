# Installation and network access

[По-русски](#ru) · [Verify the download](TESTING.md#verify-download) · [Official releases](https://github.com/hetagdarchiev/Lumen/releases)

**If an antivirus names a threat, stop the installation.** Keep protection on. Record the product, exact warning, filename, app version and SHA-256. Do not share a journal, backup, invitation, QR code or full system log. Matching the release checksum only shows that the files match.

## Windows

- **Firewall.** A computer hosting direct sync listens for connections. Grant inbound access only if you chose to host and trust the network. A personal journal works without inbound access. In **Windows Security → Firewall & network protection → Allow an app through firewall**, review old Lumen entries and their paths. Leave Public unchecked. [Windows Firewall rules](https://learn.microsoft.com/en-us/windows/security/operating-system-security/network-security/windows-firewall/rules)
- **SmartScreen.** The portable EXE has no publisher signature. An unfamiliar-file warning concerns [download reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation). Check the file and warning before opening it.
- **Antivirus.** If the warning names a detection, check the exact item and action in **Windows Security → Virus & threat protection → Protection history**. Keep the file blocked while investigating.

## Android and iPhone

The APK is distributed outside Google Play. Keep [Play Protect](https://support.google.com/android/answer/2812853) on. The SHA-256 fingerprint of the Android signing certificate is `529f0887e6317c0d15130d8b3f1c168fa66f70b49187adc74bfe7c3d246e3aef`. The file hash changes with each release. The iOS project needs Apple signing.

The live scanner requests the camera when you choose to scan. It processes frames on the phone and does not save them to your gallery. You can instead open a QR image or enter the code. Review the destination before confirming. A personal code shares the full journal. Use a Family invitation for shared items only.

<a id="ru"></a>

## Если система предупреждает о Люмене

**При обнаружении угрозы остановите установку.** Оставьте защиту включённой. Запишите название антивируса, точный текст предупреждения, версию, имя файла и SHA-256. [Сверьте файл с выпуском](TESTING.md#verify-download). Совпадение контрольной суммы подтверждает, что файлы одинаковые. Не отправляйте журнал, копии, приглашения, QR-коды или полный системный лог.

### Windows

- **Брандмауэр** может спросить о входящих подключениях, когда компьютер принимает соединения для синхронизации. Разрешайте их только в доверенной частной сети и только если сами включили эту функцию. Для ведения журнала входящие подключения не нужны. В разделе «Безопасность Windows → Брандмауэр и защита сети → Разрешить работу приложения через брандмауэр» проверьте пути к старым версиям Люмена и снимите для них отметку «Публичная». [Правила брандмауэра](https://learn.microsoft.com/ru-ru/windows/security/operating-system-security/network-security/windows-firewall/rules)
- **SmartScreen** проверяет [репутацию скачанного файла](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation). У EXE нет подписи издателя. Сверьте файл и сообщение перед запуском.
- **Антивирус** может указать название конкретной угрозы. В разделе «Безопасность Windows → Защита от вирусов и угроз → Журнал защиты» проверьте, какой объект указан в событии и какие действия выполнены. До выяснения причины оставьте файл заблокированным.

### Android и iPhone

APK распространяется вне Google Play. Оставьте [Google Play Защиту](https://support.google.com/android/answer/2812853?hl=ru) включённой. Отпечаток сертификата APK указан выше. Для iOS требуется подпись Apple.

Сканер запрашивает доступ к камере при запуске съёмки. Он обрабатывает кадры на телефоне и не сохраняет их в галерею. Можно выбрать файл с QR или вставить код вручную. Сверьте адрес и тип доступа до подключения. Личный код открывает весь журнал. Для общего доступа к отдельным подпискам используйте приглашение из раздела «Семья».
