# Люмен для Microsoft Store

**Статус — подготовка к подаче.** Приложение ещё не зарегистрировано в Partner Center. Пакет с пометкой Preview собран для проверки структуры и не подходит для загрузки в магазин. В коде нет ключей Microsoft, самоподписанных сертификатов или сценария автоматической отправки.

## 1. Проверить тип аккаунта

Откройте [условия магазина](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies) и [готовый запрос для поддержки](CERTIFICATION.md#message-for-partner-center-support). Уточните применимость пунктов 10.8.3 и 11.12. Люмен сохраняет введённые пользователем суммы без доступа к банковским счетам и позволяет приглашённым участникам обмениваться записями. Возможность публикации с личного аккаунта зависит от классификации продукта Microsoft. Публикация через организацию требует реальных данных организации. Проверьте также доступность регистрации в вашей стране и действующие условия оплаты до создания учётной записи.

Зарегистрируйтесь через [Microsoft Store Developer](https://storedeveloper.microsoft.com/), пройдите проверку, выберите приложение Windows в формате MSIX и зарезервируйте доступное имя. Рабочее название **Lumen** не гарантирует, что оно свободно. Если оно занято, согласуйте новое имя и обновите карточки, имя приложения и снимки до отправки.

## 2. Скопировать идентификаторы

В Partner Center откройте нужное приложение и страницу **Product identity**. Скопируйте значения точно, включая префикс `CN=`. Поля не содержат ключей или паролей. Имя пакета отличается от полного имени семейства пакетов и Store ID.

| Поле в [шаблоне](../../scripts/store/identity.example.json) | Источник | Переменная GitHub Actions |
| --- | --- | --- |
| Name | Package/Identity/Name | STORE_NAME |
| Publisher | Package/Identity/Publisher | STORE_PUBLISHER |
| PublisherDisplayName | Package/Properties/PublisherDisplayName | STORE_PUBLISHER_DISPLAY_NAME |
| DisplayName | Зарезервированное отображаемое имя | STORE_DISPLAY_NAME |

## 3. Собрать пакет

**Через GitHub.** В Settings → Secrets and variables → Actions → Variables задайте четыре переменные таблицы. В [Microsoft Store · MSIX](https://github.com/hetagdarchiev/Lumen/actions/workflows/store.yml) нажмите Run workflow, выберите main и включите submission. Для пробной сборки оставьте submission выключенным, переменные не требуются. Артефакт доступен семь дней. Скрипт проверяет архитектуры, содержимое, версии и соответствие манифеста введённым данным. Только Partner Center может подтвердить принадлежность имени издателю.

**Локально.** Нужны Windows, PowerShell 7.2+, [SDK .NET из global.json](../../global.json), Windows SDK с MakeAppx.exe и установленные зависимости. Запустите из корня репозитория.

```powershell
./scripts/store/Test-StoreInputs.ps1
dotnet run --project Tests -c Release -- --store
./scripts/store/Build-Store.ps1 -Mode Preview
```

Для настоящей заявки скопируйте `scripts/store/identity.example.json` в `store.identity.json` в корне, заполните четыре поля и выполните следующую команду. Файл игнорируется Git. Папка результата должна быть новой или пустой.

```powershell
./scripts/store/Build-Store.ps1 -Mode Submission -IdentityPath ./store.identity.json -OutputDirectory ./store-output/PartnerCenter
```

[Сценарий](../../scripts/store/Build-Store.ps1) использует версию проекта с нулевой четвёртой частью. Для следующего выпуска задайте возрастающую версию через `-PackageVersion A.B.C.0` либо поле version в Actions. В Partner Center передавайте **только файл с окончанием -Submission.msixbundle**. Пакет содержит автономные приложения x64 и ARM64 для Windows 10 версии 2004 и новее. Проверки [Test-Store.ps1](../../scripts/store/Test-Store.ps1) не заменяют сертификацию. Microsoft подписывает принятые пакеты MSIX. Отдельная подпись SignPath для этого канала не требуется. [Варианты подписи](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) · [Требования к пакету](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements)

## 4. Заполнить заявку

- Используйте [английскую](listings/en-US.md), [русскую](listings/ru-RU.md), [испанскую](listings/es-ES.md), [японскую](listings/ja-JP.md) и [китайскую](listings/zh-CN.md) карточки. В каждой проверьте название, описания и ключевые фразы.
- Загрузите StoreTile.png размером 300 × 300 и пять снимков из папки соответствующего языка. Для повторной генерации выполните команды ниже. Снимки 1600 × 900 создаются из настоящего интерфейса с вымышленным журналом. При установке журнал остаётся пустым. [Требования к снимкам](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/screenshots-and-images)
- Укажите [политику конфиденциальности](https://github.com/hetagdarchiev/Lumen/blob/main/docs/PRIVACY.md), [русский перевод](https://github.com/hetagdarchiev/Lumen/blob/main/docs/PRIVACY.ru.md), [поддержку](https://github.com/hetagdarchiev/Lumen/issues) и [правила семейного доступа](FAMILY.md). Никогда не публикуйте личные данные в Issues.
- Используйте [заметки для сертификации](CERTIFICATION.md), включая обоснование runFullTrust. Подтвердите цены, рынки, контактные данные, права, конфиденциальность, экспортные сведения и анкету возрастного рейтинга самостоятельно. При желании выберите ручную публикацию после одобрения. Не отправляйте заявку с незакрытыми требованиями.

```powershell
$env:LUMEN_PREVIEWS = Join-Path $PWD 'store-output/screens'
dotnet run --project Tests -c Release -- --store-screens
```

## 5. Проверить после выдачи идентификатора

На отдельном тестовом профиле проверьте установку через закрытую тестовую аудиторию Store, отказ от согласия и повторный запуск, действия в трее, локальный OCR, подключение двух устройств, импорт копии, сброс и обновление. В MSIX данные хранятся отдельно в LocalState/Lumen, встроенная проверка GitHub и автозапуск через реестр отключены. Для перехода с EXE сначала сохраните зашифрованную копию в старой версии, затем импортируйте её через настройки версии Store. Сверьте записи до удаления старого профиля. Подключения настройте заново.

[Удаление и сброс](../UNINSTALL.md#ru) · [Обычные Windows EXE и SignPath](../SIGNPATH.md)
