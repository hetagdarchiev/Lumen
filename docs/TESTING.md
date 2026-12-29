# Lumen 2.0.0 · Verification

[Build and reproduce](BUILD.md) · [Client and relay checks](https://github.com/hetagdarchiev/Lumen/actions/runs/52569120714) · [Changelog](../CHANGELOG.md)

The local release run covered **482 checks** in the projects below. This count excludes screenshots, manual device checks, repeated runs and CI reruns. The desktop and Android binaries used the [application sources at 7761a22](https://github.com/hetagdarchiev/Lumen/commit/7761a22cd7f3f33da2f028a53c98eb46718b6a59).

| Project | Passed | Examples |
| --- | ---: | --- |
| [ModelTests](../ModelTests) | 222 | Transfers, merging offline limits, budget history, debt balances, recurring items, receipt parsing, migration from 1.x, protected backups, access rules |
| [SyncTests](../SyncTests) | 82 | Pairing, identity checks, interrupted transfers, offline changes, address changes, reconnect after wake |
| [PeerTests](../PeerTests) | 58 | 15 personal journal cases and 43 family checks using separate clients, including permission changes and revocation |
| [RelayTests](../RelayTests) | 28 | Three concurrent writers, encrypted snapshots, owner-only removal, family tunnel, recovery after disconnect |
| [Tests](../Tests) | 78 | Five languages, four viewport widths, editing and filtering mixed-case categories, form submissions, QR codes, locking, family roles, no network setup by default |
| [Stress tests](../Tests/StressTests.cs) | 6 | 20,000 records, cached views, delayed posting after space becomes available |
| [WindowsTests](../WindowsTests) | 8 | Windows key protection, native window, tray, shortcuts, second launch and local OCR |

### A journal with 20,000 records

| Environment | Import | Reopen and first frame | Median tab switch | Slowest tab switch |
| --- | ---: | ---: | ---: | ---: |
| Local Windows test machine | 361 ms | 933 ms | 71 ms | 123 ms |
| [GitHub Actions on Windows](https://github.com/hetagdarchiev/Lumen/actions/runs/52569120714/job/162656216945) | 389 ms | 1,144 ms | 80 ms | 141 ms |

Each row describes one stress test with an encrypted journal and no displayed window. Tab timings use cached views. Device, disk, graphics and journal contents affect performance.

An additional **11 integration checks** passed in the [Linux job](https://github.com/hetagdarchiev/Lumen/actions/runs/52569120714/job/162656216408). Two standard clients used the container deployment through Caddy, with a localhost certificate trusted by the test process. HTTPS covered personal sync with the first client paused and recovery of both journals. An encrypted WebSocket connection carried the family protocol, including the member role, one selected subscription, a shopping edit, a price change and revocation. Test source is in [HttpsChecks.cs](../RelayTests/HttpsChecks.cs).

## Device and network checks

- **Windows ↔ Android.** An Android 15 emulator paired with the Windows sync test host via QR. Changes reached both ends. The test included loss of connectivity, local edits and reconnection.
- **Android ↔ Android.** Two Android 15 emulators on a virtual Wi-Fi network retained their family pairing and languages while upgrading from 1.3.0 through the test builds. With a Chinese organizer and an English member, a shared limit of 18,000 RUB and an expense of 1,548.05 RUB left 16,451.95 RUB on both. The tests also covered a subscription edit while the organizer's screen was locked with background sharing enabled, and a shared shopping list.
- **Conflicting limits.** Two offline journals created different March budgets for the same category, with different capitalization. Both merged to one visible limit. Editing and deleting it left February intact. Importing the old backups did not bring the competing March records back. The phone UI showed the same combined spending in the chart and the category filter. A separate [three-client check](../PeerTests/Program.cs) kept a tablet client offline until after the edit, reconnected it and then deleted the limit from that client. The three encrypted journals converged and other budgets stayed intact.
- **Android lock and OCR.** A separate emulator rejected an unregistered simulated fingerprint. The enrolled fingerprint unlocked the journal and opened the pending task action after a cold launch. A synthetic receipt produced the expected total of 26.90 and date of 2026-09-22 on Android and Windows.
- **Optional relay.** Local ASP.NET Core integration tests covered private and family modes. Linux CI built the container, checked its health, rejected unauthenticated room creation, verified storage permissions and validated the Caddy configuration. Public DNS, HTTPS issuance and long-distance connections depend on the deployment. No public service is provided.

### One charge, two devices

The member marked a 1,121.51 RUB bill as paid. The other phone recorded a reimbursement of 560.75 RUB. Both phones showed the member's remaining share of 560.76 RUB and the same payment status. The organizer's interface is in Simplified Chinese and the member's is in English. This is a shared ledger entry. No money was transferred.

<p align="center">
  <img src="../Preview/verification/android-organizer.png" width="32%" alt="Chinese organizer screen showing the reimbursed share">
  <img src="../Preview/verification/android-member.png" width="32%" alt="English member screen showing the same charge and shares">
</p>

## iPhone and iPad

The [ARM64 Release build](https://github.com/hetagdarchiev/Lumen/actions/runs/52572949041/job/162669543061) completed on a Mac with Xcode 26.6. Both the app and the embedded WidgetKit extension passed `plutil` validation. The ARM64 device and Apple Silicon simulator archives matched the GitHub Actions digests. Both contained an app and a widget for the expected CPU, localized system strings in all five languages, four app shortcuts and the `lumen-personal` URL scheme. The linker reported IL2104 for `Avalonia.DesignerSupport`. This is a trimming warning in a dependency. The unsigned device build has not been run on hardware. See [Apple signing](BUILD.md#iphone).

The iPhone 17 simulator on both [Apple Silicon](https://github.com/hetagdarchiev/Lumen/actions/runs/52573032285/job/162669837279) and [Intel](https://github.com/hetagdarchiev/Lumen/actions/runs/52572949041/job/162669542600) opened the dashboard, the task editor while Lumen was running and the expense editor after the process was terminated. A separate [SwiftUI sender](../.github/scripts/widget-links.swift) opened the same URLs as the widget. The [Xcode UI test](../.github/scripts/test-links.swift) handled the system confirmation. Apple Vision checked two visible labels per screen. In an earlier Intel run, some letters disappeared when Lumen returned to the foreground. After [refreshing the graphics cache on resume](../Lumen.iOS/ResumeSurface.cs), all six screenshots showed complete labels. These checks cover URL handling and rendering. They do not simulate adding a widget to a physical phone.

<p align="center">
  <img src="../Preview/verification/iphone-home.png" width="30%" alt="iPhone simulator displaying the dashboard with a sample balance">
  <img src="../Preview/verification/iphone-task.png" width="30%" alt="iPhone simulator showing a blank task editor after the app resumed">
  <img src="../Preview/verification/iphone-expense.png" width="30%" alt="iPhone simulator showing the expense editor after a cold launch">
</p>

## Packages

The Android APK uses the same signing certificate as 1.3.0. The installed package on both Android emulators matched the APK’s SHA-256 digest after the final upgrade. Both could still update repayment status. The v1, v2 and v3 signatures, native libraries for four ABIs, 16 KB alignment for 64-bit libraries and five packaged OCR models were checked. The signing certificate SHA-256 fingerprint is `529f0887e6317c0d15130d8b3f1c168fa66f70b49187adc74bfe7c3d246e3aef`. The hash of the APK itself is in [SHA256SUMS.txt](https://github.com/hetagdarchiev/Lumen/releases/download/v2.0.0/SHA256SUMS.txt).

All six desktop files passed structural checks for their target architectures, bundled application assembly, archive contents and executable permissions where applicable.

The SHA-256 digest of the local `SHA256SUMS.txt` before upload was `72a7e9e73c537fb7134ba0b01b378fc97f6a73720c37e64f85d7c16202fe1d1a`. The [download test](../.github/workflows/downloads.yml) uses this digest before checking each package.

## Boundaries

These checks use synthetic data. They do not establish battery life, delivery timing on a particular carrier or router, or behavior under every manufacturer's background restrictions. Physical Android phones, a signed installation on iPhone or iPad, Face ID, actual store distribution, Windows publisher trust and Apple notarization remain outside this run. Keep independent backups. [Report an issue](https://github.com/hetagdarchiev/Lumen/issues/new?template=bug.yml) with invented records and no pairing keys, private files or QR images.

## Кратко по-русски

Локально прошли 482 проверки. В число входят тесты журнала, сети, семейного доступа, сервера, интерфейса, нагрузки и интеграции с Windows. Снимки, повторы и ручные проверки в него не включены. В тесте на 20 000 записей повторное открытие и первый кадр без вывода окна заняли 933 мс, медиана переключения разделов составила 71 мс.

На двух эмуляторах Android 15 проверены обновление, обмен без ПК, доступ при блокировке экрана организатора с включённой службой, общий бюджет и покупки. Отдельно проверены личный обмен с ПК, распознавание тестового чека и виртуальный отпечаток пальца. На Linux прошли ещё 11 проверок личного и семейного обмена по HTTPS и WSS через временный сервер с Caddy. В отдельных журналах проверены одновременное создание разных лимитов для одной категории без сети, их слияние, редактирование и восстановление из старых копий. Физические телефоны и публичный сервер не использовались.

Сборка ARM64 для iOS прошла без ошибок, с предупреждением IL2104 при удалении неиспользуемого кода в `Avalonia.DesignerSupport`. В симуляторе iPhone 17 на Mac с Apple Silicon и Intel открылись обзор, форма задачи при возврате из другого приложения и форма расхода после полного завершения процесса. После исправления отрисовки пропавшие буквы на Intel снова видны. Проверялись ссылки виджета через тестовое приложение. Для установки на физический iPhone и проверки Face ID нужны устройство и подпись Apple.
