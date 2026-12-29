# Сборка и тестирование Люмена 2.0

[Для пользователя](GUIDE.txt) · [Как развернуть сервер](RELAY.md) · [Журнал выпусков](../CHANGELOG.md)

Установите **.NET SDK 10.0.405** из [дистрибутивов .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). Версия закреплена в [global.json](../global.json). Выполняйте команды из корня репозитория. При восстановлении зависимостей требуется доступ к NuGet. Файл `env.ps1` нужен только для изоляции локального кэша при разработке.

| Проект | Назначение |
| --- | --- |
| [Lumen](../Lumen) | Общий интерфейс на Avalonia 11.3.24, финансы, календарь, локализация, защита данных и сетевые протоколы |
| [Lumen.Desktop](../Lumen.Desktop) | Окно для ПК, один экземпляр на профиль, горячие клавиши и интеграция с Windows |
| [Lumen.Android](../Lumen.Android) | Android Keystore, системный виджет, уведомления, камера, OCR и семейная служба |
| [Lumen.iOS](../Lumen.iOS) | UIKit, Keychain, Vision, системные уведомления и расширение WidgetKit |
| [Lumen.Relay](../Lumen.Relay) | Необязательный сервер ASP.NET Core для обмена между разными сетями |
| [THIRD-PARTY-NOTICES.txt](../THIRD-PARTY-NOTICES.txt) | Сведения о компонентах, включая Lucide, Inter, Noto Sans CJK, ZXing.Net и Tesseract |

## Windows, macOS и Linux

```sh
dotnet --version
dotnet run --project Lumen.Desktop -c Release
```

Команда открывает обычное приложение и использует системную папку данных текущего пользователя. Для тестов с искусственными данными используйте отдельные проекты из раздела «Проверки».

Выпуск одного исполняемого файла с включённым .NET для Windows 10 версии 2004 или новее

```sh
dotnet publish Lumen.Desktop -c Release -r win-x64 --self-contained true -p:LumenWindows=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o published/win-x64
```

Для Windows ARM64 замените оба вхождения `win-x64` на `win-arm64`. Проект использует Windows SDK для локального OCR и DPAPI. Путь к исполняемому файлу — `published/win-x64/Lumen.Desktop.exe`. При переносе файла включите автозапуск заново, чтобы обновить путь.

Для Linux и macOS выберите `linux-x64`, `linux-arm64`, `osx-x64` или `osx-arm64`. Для упаковки нужны Node.js с функцией `zlib.crc32` и библиотека sharp из [package.json](../package.json). Пример для Bash

```sh
npm install
rid=linux-x64
dotnet publish Lumen.Desktop -c Release -r "$rid" --self-contained true -p:LumenWindows=false -o "published/$rid"
node package-desktop.mjs "$rid"
```

Архивы появятся в `packages`. Для Linux нужны glibc и X11 либо XWayland. В macOS и Linux распознавание текста на фотографии использует исполняемый файл Tesseract и установленную языковую модель. Поддерживаются пути `/usr/bin`, `/usr/local/bin`, `/opt/homebrew/bin` и `/opt/local/bin`. Для чтения QR Tesseract не нужен.

При упаковке macOS с Windows можно проверить обе папки `published/osx-*` сценарием [sign-macos.ps1](../sign-macos.ps1) перед запуском Node. Сценарию нужны PowerShell на .NET 11 и `Microsoft.NET.HostModel.dll` от SDK 11. Он проверяет и при необходимости добавляет локальную подпись Mach-O. Для доверенной публикации в macOS отдельно нужны Developer ID и нотариализация.

## Android

Установите JDK 17, Android SDK Platform 36 и Build Tools 36.0.0. Минимальная версия приложения — Android 6 (API 23). При необходимости передайте пути свойствами `-p:AndroidSdkDirectory` и `-p:JavaSdkDirectory`.

```sh
dotnet workload install android --version 10.0.405
dotnet build Lumen.Android -c Debug -r android-arm64
dotnet publish Lumen.Android -c Release -f net10.0-android36.0 -p:AndroidPackageFormats=apk
```

Для эмулятора x86-64 используйте `-r android-x64` при отладке. Без указания архитектуры выпускается общий APK для ARM64, ARMv7, x86 и x86-64. [OcrAssets.targets](../Lumen.Android/OcrAssets.targets) загружает [Tesseract4Android 4.9.0](https://github.com/adaptech-cz/Tesseract4Android/tree/4.9.0) и пять моделей [tessdata_fast 4.1.0](https://github.com/tesseract-ocr/tessdata_fast/tree/4.1.0) в `Lumen.Android/obj/ocr-v1` и проверяет SHA-256 каждого файла. При отсутствии сети можно заранее заполнить кэш файлами с указанными именами и контрольными суммами. Во время распознавания загрузка не требуется.

Для собственной подписи настройте AndroidKeyStore, AndroidSigningKeyStore, AndroidSigningKeyAlias, AndroidSigningKeyPass и AndroidSigningStorePass через локальный секрет или защищённую среду сборки. Не добавляйте ключи и пароли в Git. Обновить официальный APK поверх установленной версии без очистки данных можно только при совпадении идентификатора `app.lumen.personal` и сертификата. Закрытого ключа в репозитории нет.

```sh
apksigner verify --verbose --print-certs Lumen-2.1.0-Android.apk
zipalign -c -P 16 4 Lumen-2.1.0-Android.apk
```

Отпечаток SHA-256 сертификата выпуска

```text
529f0887e6317c0d15130d8b3f1c168fa66f70b49187adc74bfe7c3d246e3aef
```

## iPhone

Потребуются Mac с Xcode и среда .NET для iOS. Для Xcode 26.6 выберите комплект workload 10.0.401, для Xcode 27.2 — 10.0.405. Перед сменой версии проверьте [выпуски .NET для iOS](https://github.com/dotnet/macios/releases) и [установленные инструменты GitHub](https://github.com/actions/runner-images/blob/main/images/macos/macos-26-Readme.md). Целевая версия системы начинается с iOS 15.

```sh
xcodebuild -version
dotnet workload install ios --version 10.0.401
open -a Simulator
bash build-ios.sh simulator
```

Сценарий выбирает архитектуру симулятора, компилирует [виджет Swift](../Lumen.iOS/Widget), проверяет его внутри пакета и запускает приложение в уже загруженном симуляторе. Выберите iPhone в Simulator, если устройство ещё не запущено.

Для физического iPhone нужны сертификат и профиль подписи приложения. Для виджета дополнительно укажите путь к файлу профиля расширения с идентификатором `$BUNDLE_ID.widget`. Если `WIDGET_PROFILE` не задан, приложение собирается без виджета. Переменная `DEVICE_ID` нужна только для установки на подключённое устройство.

```sh
security find-identity -v -p codesigning
xcrun devicectl list devices
export BUNDLE_ID='<идентификатор приложения из профиля>'
export APPLE_CERT='<название сертификата в Связке ключей>'
export APPLE_PROFILE='<имя или UUID установленного профиля приложения>'
export WIDGET_PROFILE='<путь к профилю расширения .mobileprovision>'
export DEVICE_ID='<идентификатор подключённого iPhone>'
bash build-ios.sh device
```

Сценарий выводит пути к подписанному приложению и найденным IPA. Для распространения через TestFlight нужны отдельная подпись для распространения и App Store Connect. Сертификатов и профилей в исходниках нет.

Вручную запускаемый [сценарий GitHub Actions](../.github/workflows/ios.yml) использует стандартный Mac с Intel или Apple Silicon. По умолчанию он собирает приложение для симулятора и неподписанный пакет ARM64, проверяет наличие WidgetKit и запускает приложение. Для отдельной проверки интерфейса снимите флажок `build_device`. В симулятор дополнительно устанавливается [тестовое приложение SwiftUI](../.github/scripts/widget-links.swift). Оно открывает ссылки виджета через `openURL` и не входит в пакет Люмена. [Тест Xcode](../.github/scripts/test-links.swift) нажимает кнопку и подтверждает только запрос от Widget Links на открытие Люмена. Скрипт [проверки экранов](../.github/scripts/check-screen.swift) распознаёт текст на снимках симулятора. Сначала он ждёт главного экрана, затем формы задачи по ссылке `lumen-personal://quick/task`. После завершения процесса открывает `lumen-personal://quick/expense` и проверяет форму операции. Архивы для проверки не устанавливаются на обычный iPhone без подписи.

Если для `macos-26` нет свободных машин Apple Silicon, для параметра `machine` можно выбрать `macos-15`. В этом режиме сборка симулятора ARM64 выполняется на Mac с Intel и macOS 26. Следующее задание загружает полученный пакет из того же запуска, проверяет архитектуру приложения и виджета и выполняет [те же проверки экрана](../.github/actions/ios-simulator/action.yml) на Mac с Apple Silicon и Xcode 26.3. Состав системного образа можно сверить в [описании macOS 15 для ARM64](https://github.com/actions/runner-images/blob/main/images/macos/macos-15-arm64-Readme.md).

## Проверки

```sh
dotnet run --project ModelTests -c Release
dotnet run --project SyncTests -c Release
dotnet run --project PeerTests -c Release
dotnet run --project RelayTests -c Release
dotnet run --project Tests -c Release
dotnet run --project Tests -c Release -- --phone
dotnet run --project Tests -c Release -- --stress
dotnet run --project Tests -c Release -- --showcase
```

- **ModelTests** проверяет суммы, регулярные операции, импорт старых журналов, шифрование, копии, разрешения семьи и обработку чеков.
- **SyncTests** проверяет сопряжение, проверку устройства, обрывы связи и переподключение.
- **PeerTests** проверяет защищённый обмен между несколькими локальными экземплярами и отзыв доступа.
- **RelayTests** запускает временный сервер на loopback. Тестирует одновременные правки с трёх клиентов, удаление, повторное подключение и передачу семейных данных внутри отдельного TLS-сеанса. Незашифрованный HTTP разрешён только в локальном режиме тестов. При обычном подключении нужен HTTPS.
- **Tests** рендерит интерфейс в памяти на четырёх размерах окна. Проверяет пять языков, формы, блокировку, семейный раздел и сканирование QR. Параметр `--qr` запускает 20 проверок приглашений, отказа, повторного нажатия и чтения PNG и JPEG. `--shortcuts` проверяет отложенный запуск пяти действий до первой отрисовки. `--phone` запускает отдельную проверку подписей кнопок и полей на пяти ширинах от 320 до 540 и на каждом языке. `--stress` проверяет 20 000 записей, пропуск повторной сортировки и работу на пределе объёма. `--showcase` сохраняет снимки экранов на вымышленных данных. Для выбора папки укажите переменную окружения `LUMEN_PREVIEWS`.
- **WindowsTests** запускайте командой `dotnet run --project WindowsTests -c Release` на Windows с установленной английской моделью OCR и доступной графической сессией. Тест использует отдельный профиль. Проверяются DPAPI, локальное распознавание чека, клавиатура, трей и повторный запуск. Автозагрузка пользователя не меняется.

[Сценарий CI](../.github/workflows/checks.yml) собирает приложения под Windows, Linux и Android. На Linux он запускает контейнер Relay, проверяет `/health`, запрет создания комнаты без ключа, запись в том от непривилегированного пользователя и конфигурацию Caddy. Для интеграционной проверки [временный профиль Compose](../RelayTests/compose.ci.yaml) привязывает порты к loopback. У Caddy локальный сертификат, его удостоверяющий центр передаётся только тестовому процессу в `SSL_CERT_FILE`. [Проверка HTTPS](../RelayTests/HttpsChecks.cs) использует обычные конструкторы клиентов, стандартную проверку сертификатов и защищённые WebSocket-соединения.

### Проверка опубликованных файлов

[Проверка загрузок](../.github/workflows/downloads.yml) запускается вручную из ветки `main` для публичного предварительного или стабильного выпуска. В **Actions → Lumen desktop downloads → Run workflow** укажите версию без буквы `v` и SHA-256 локального файла `SHA256SUMS.txt`, вычисленный до загрузки. В PowerShell используйте `(Get-FileHash ./SHA256SUMS.txt).Hash.ToLowerInvariant()`. На Linux подойдёт `sha256sum SHA256SUMS.txt`, на Mac — `shasum -a 256 SHA256SUMS.txt`. Скопируйте только 64 символа хеша. Для параметра `apple_silicon` выберите `macos-26` или `macos-15`. В обоих случаях проверяется запуск на процессоре ARM64.

В каждой из шести временных систем GitHub [скрипт загрузки](../.github/scripts/download.mjs) получает общедоступный список и сверяет его с введённым значением. Затем он проверяет контрольную сумму пакета для этой системы. При несовпадении запуск блокируется. Задачи выполняются отдельно под Windows, Linux и macOS для двух архитектур. Они проверяют создание зашифрованного журнала, появление обычного окна и повторный запуск с тем же профилем. Сценарий рассчитан на одноразовые машины без пользовательских данных. На Linux клиент дважды запускается из разных папок в каждом из двух пустых профилей. Для одного профиля задаётся новый абсолютный путь `XDG_DATA_HOME` с пробелами, второй использует `$HOME/.local/share`. Проверяется сохранность ключа и режимы доступа `700` для нового каталога и `600` для журнала и ключа. [Где искать прежний журнал](LINUX.md#ru).

Ещё две задачи проверяют [обновление с 1.3.0](../.github/scripts/UpgradeTests/Program.cs) в Windows x64 и Linux x64. Они загружают оба выпуска, открывают старую версию в новом профиле и добавляют тестовые записи с уникальными идентификаторами. После повторного запуска 1.3.0 и двух запусков новой версии тест читает отдельную копию зашифрованного журнала. Он сверяет исходное содержимое байт за байтом, а также проверяет имя профиля, сумму расхода, цену подписки и отметку о завершении задачи.

В macOS [проверка окна](../.github/scripts/check-mac-window.swift) ждёт окно именно запущенного процесса. Если [системная проверка разрешения](https://developer.apple.com/documentation/coregraphics/cgpreflightscreencaptureaccess()) позволяет читать изображение, [ScreenCaptureKit](https://developer.apple.com/documentation/screencapturekit/sccontentfilter) выбирает только это окно Люмена. Vision ищет подписи на экране обзора пустого журнала. В обычном сценарии снимки не сохраняются. Если разрешения нет, проверяется только наличие окна. Тест не запрашивает дополнительных прав.

Для диагностики графики есть отдельная [проверка экрана macOS](../.github/workflows/mac-preview.yml). В ветке `main` задайте `version`, `manifest_sha256` и выберите `machine`. На временном Mac с пустым профилем скрипт ищет окно тестового процесса с идентификатором `app.lumen.desktop`. После распознавания двух подписей на экране обзора он сохраняет по одному снимку первого и повторного запуска в `Lumen-mac-samples` на три дня. Этот сценарий требует уже имеющегося у машины разрешения на чтение окна и не запускается в обычной проверке загрузок.

## Проверка на устройствах

1. Установите предыдущую версию на тестовый профиль, создайте несколько записей и сохраните копию. После обновления проверьте сохранность записей, языка и сопряжения. Задайте PIN и включите блокировку. После перезапуска быстрые команды должны ждать разблокировки.
2. В одной сети создайте личный код на ПК. Считайте QR телефоном, добавьте задачу на ПК, затем расход в выбранный кошелёк на телефоне. Отключите сеть, измените разные записи и восстановите соединение. Проверьте слияние, удаление и повторный запуск.
3. Оставив ПК выключенным, пригласите второй телефон через F1. Выберите одну подписку. Убедитесь, что личные данные недоступны. Проверьте смену роли, оплату, отметку возврата, список покупок и бюджет. Отзовите доступ при открытой форме и убедитесь, что устаревшие правки не применяются.
4. На Android проверьте фон при заблокированном экране, остановку службы из уведомления, отказ в разрешении и выход из семьи. На iPhone проверьте возврат в приложение во время незавершённой отправки.
5. Для разных сетей следуйте [инструкции Relay](RELAY.md). После удаления серверной копии L2 локальные записи должны сохраниться.

## Хранение данных и локализация

Журнал вмещает до 20 000 действующих записей и до 5 000 000 кодовых единиц UTF-16 в сериализованном JSON. В профиле пользователя внутри LocalApplicationData находится каталог `Lumen`. С версии 2 личный журнал, семейное состояние и секреты сопряжения хранятся в зашифрованных файлах, даже если у них осталось расширение `.json`. Выбор языка и некоторые локальные флаги остаются отдельными. Сохраняйте копии через интерфейс. Не передавайте другим людям файлы каталога данных.

Русские строки служат ключами для словарей [en, es, zh и ja](../Lumen/Localization). Системные строки iOS размещены в каталогах `.lproj`, Android — в `Resources`. Для иероглифов в комплект входит [Noto Sans CJK SC Regular](https://github.com/notofonts/noto-cjk) с лицензией SIL OFL. На Android он включается один раз как AndroidAsset. CjkFontCollection использует внутренний API Avalonia 11.3.24 для загрузки шрифта из потока. Предупреждение AVA3001 относится к этому API. После обновления Avalonia повторно проверьте китайский и японский интерфейсы.

На Android экран и [семейная служба](../Lumen.Android/FamilyService.cs) используют один журнал. [Служба connectedDevice](https://developer.android.com/develop/background-work/services/fgs/service-types#connected-device) запускается по желанию пользователя и привязана к выбранной семье. Уведомление позволяет остановить обмен. Системные ограничения [Doze](https://developer.android.com/training/monitoring-device-state/doze-standby) могут прервать связь. Личный обмен при сворачивании Android приостанавливается. На iOS [FamilyBackgroundTransfer](../Lumen.iOS/FamilyBackgroundTransfer.cs) запрашивает [краткую задачу UIKit](https://developer.apple.com/forums/thread/85066) только для завершения текущего обмена. Внутренний предел составляет семь секунд. iOS может прервать задачу раньше.
