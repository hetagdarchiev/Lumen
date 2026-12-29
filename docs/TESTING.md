# Lumen 2.1.0 · Verification

[Build and reproduce](BUILD.md) · [Windows, Linux and Android CI](https://github.com/hetagdarchiev/Lumen/actions/runs/52618855385) · [iOS workflow](https://github.com/hetagdarchiev/Lumen/actions/runs/52618873711) · [Check a download](#verify-download) · [Security notices](SECURITY.md)

**562 checks passed locally.** These include 236 model tests, 82 sync tests, 58 peer tests, 28 relay tests, 144 UI checks, 6 stress checks and 8 Windows checks. The [20 QR checks](../Tests/QrJoinTests.cs) in the UI suite cover personal and family invitations over LAN and HTTPS, PNG and JPEG, destination preview, cancellation, input validation and duplicate taps. The local stress run imported 20,000 encrypted records in 352 ms. Reopening and rendering the first frame took 1,018 ms. Median cached tab switching took 61 ms.

### Android 15 and Windows

- The signed four-architecture APK on an Android 15 emulator matched the local release file by SHA-256. A fresh journal had no starter entries. The emulator camera was fed a test pairing image. The phone requested camera access, showed the destination and waited for confirmation. A task came from the Windows test host, its completed state went back, and a second task arrived on Android. The host ran the Lumen sync library on loopback through the emulator gateway. Physical Wi-Fi routers, phone optics and camera autofocus were outside this test.
- For an in-place update from 2.0.1, the tester added one task and marked one sample task complete. Both remained after upgrading. The seven untouched tasks and sample balance disappeared. [Model tests](../ModelTests/LegacyExamplesTests.cs) also cover backups and merges.
- All six desktop packages contained the same Lumen library. Windows Defender reported no threats in the folder containing the seven release binaries. This is a point-in-time scan on Windows. The Windows builds have no Authenticode signature. The APK passed v1/v2/v3 signature checks with the previous certificate, four ABI checks, 64-bit 16 KB library alignment checks and five OCR model hash checks. The local [SHA256SUMS.txt](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/SHA256SUMS.txt) digest was `964598411b536489bfb4fdf5386c3d16f6a51ecc1bcb142775e57d07fd89e730`.
- All ten assets on GitHub matched the local files by SHA-256. An anonymous download of the checksum manifest matched the local manifest.

<p>
  <img src="../Preview/verification/empty-210.png" width="30%" alt="Fresh Android journal with no transactions">
  <img src="../Preview/verification/qr-210.png" width="30%" alt="QR destination before connecting to the test host">
  <img src="../Preview/verification/tasks-210.png" width="30%" alt="Task created on Windows and another completed on Android">
</p>

### Desktop downloads and iPhone

The [eight download checks](https://github.com/hetagdarchiev/Lumen/actions/runs/52620948666) passed. The Windows and Linux builds on x64 and ARM64, along with both macOS packages, opened twice on clean profiles. Vision confirmed dashboard labels on both launches on [Intel](https://github.com/hetagdarchiev/Lumen/actions/runs/52620948666/job/162835038054) and [Apple Silicon](https://github.com/hetagdarchiev/Lumen/actions/runs/52620948666/job/162835038495). The upgrade tests on [Windows](https://github.com/hetagdarchiev/Lumen/actions/runs/52620948666/job/162835038577) and [Linux](https://github.com/hetagdarchiev/Lumen/actions/runs/52620948666/job/162835038509) opened a 1.3.0 journal with three inserted records. On both launches of 2.1.0 the three records remained visible and the original examples were gone.

The [unsigned iPhone build](https://github.com/hetagdarchiev/Lumen/actions/runs/52618873711/job/162827949774) succeeded with one linker warning, IL2104 in `Avalonia.DesignerSupport`. The iPhone camera still needs a physical-device test with an Apple-signed build.

The [iPhone simulator](https://github.com/hetagdarchiev/Lumen/actions/runs/52618873711/job/162827949263) displayed the dashboard, opened the task editor from a widget link while the app was running, then opened the expense editor after the app had been terminated. The test read two expected labels on each screen.

### Проверки версии 2.1.0

Прошли 562 автоматические проверки. На эмуляторе Android 15 камера считала тестовый QR с адресом модуля синхронизации, запущенного на Windows. После подтверждения задачи синхронизировались в обе стороны. При обновлении с 2.0.1 сохранились созданная задача и изменённый пример. Для проверки камеры iPhone нужен физический телефон с подписанной сборкой.

Все десять файлов на GitHub совпали с локальными по SHA-256. Все шесть сборок для ПК открылись дважды. При обновлении с 1.3.0 на Windows и Linux сохранились три добавленные вручную записи. [Результаты восьми проверок](https://github.com/hetagdarchiev/Lumen/actions/runs/52620948666).

В [симуляторе iPhone](https://github.com/hetagdarchiev/Lumen/actions/runs/52618873711/job/162827949263) открылись обзор, форма задачи по ссылке из виджета и форма расхода после завершения приложения. Сборка для физического iPhone прошла без ошибок с одним предупреждением IL2104 в библиотеке Avalonia.

---

# Lumen 2.0.1 · Historical verification

[Build and reproduce](BUILD.md) · [Client and relay checks](https://github.com/hetagdarchiev/Lumen/actions/runs/52600378948) · [Changelog](../CHANGELOG.md)

The local release run covered **534 checks** in the projects below. This count excludes screenshots, manual device checks, repeated runs and CI reruns. The [application code](https://github.com/hetagdarchiev/Lumen/commit/2ed7476fa115ef5f5cfa58cdc6cf9cbff0a58b07) is the same across the release packages and the iOS project.

| Project | Passed | Examples |
| --- | ---: | --- |
| [ModelTests](../ModelTests) | 228 | User data directories, transfers, merging offline limits, budget history, debt balances, recurring items, receipt parsing, migration from 1.x, protected backups, access rules |
| [SyncTests](../SyncTests) | 82 | Pairing, identity checks, interrupted transfers, offline changes, address changes, reconnect after wake |
| [PeerTests](../PeerTests) | 58 | 15 personal journal cases and 43 family checks using separate clients, including permission changes and revocation |
| [RelayTests](../RelayTests) | 28 | Three concurrent writers, encrypted snapshots, owner-only removal, family tunnel, recovery after disconnect |
| [Tests](../Tests) | 124 | Five languages, four export types on Android and desktop/iOS, update headers, category filters, forms, QR codes, locks, family roles, five [cold shortcut tests](../Tests/ShortcutTests.cs), 25 [mobile layout checks](../Tests/MobileLayoutTests.cs) |
| [Stress tests](../Tests/StressTests.cs) | 6 | 20,000 records, cached views, delayed posting after space becomes available |
| [WindowsTests](../WindowsTests) | 8 | Windows key protection, native window, tray, shortcuts, second launch and local OCR |

### A journal with 20,000 records

| Environment | Import | Reopen and first frame | Median tab switch | Slowest tab switch |
| --- | ---: | ---: | ---: | ---: |
| Local Windows test machine | 318 ms | 1,095 ms | 80 ms | 141 ms |
| [GitHub Actions on Windows](https://github.com/hetagdarchiev/Lumen/actions/runs/52600378948/job/162764439296) | 237 ms | 724 ms | 50 ms | 113 ms |

Each row describes one stress test with an encrypted journal and no displayed window. Tab timings use cached views. Device, disk, graphics and journal contents affect performance.

An additional **11 integration checks** passed in the [Linux job](https://github.com/hetagdarchiev/Lumen/actions/runs/52600378948/job/162764438772). Two standard clients used the container deployment through Caddy, with a localhost certificate trusted by the test process. HTTPS covered personal sync with the first client paused and recovery of both journals. An encrypted WebSocket connection carried the family protocol, including the member role, one selected subscription, a shopping edit, a price change and revocation. Test source is in [HttpsChecks.cs](../RelayTests/HttpsChecks.cs).

### Data directories on Linux

In the [2.0.0 preview](https://github.com/hetagdarchiev/Lumen/actions/runs/52578694168), both Linux builds failed to put the journal under a missing `XDG_DATA_HOME`. [The regression test](../ModelTests/ProfileDirectoryTests.cs) reproduces the empty system path. It checks that [2.0.1](../Lumen/Storage/ProfileDirectory.cs) creates the private profile before writing and ignores an unrelated file in the launch directory. [Recovering an existing journal](LINUX.md).

The same Linux job passed **two additional Linux-specific model checks** for a missing XDG directory and Unix permissions. Together with the 11 network checks and 534 local checks, that makes **547 checks**. Launch tests are counted separately. In a clean profile with a custom XDG directory containing a space and in a second profile with the default path, the built application opened a window twice from different working directories, reused its key and kept the directory at mode 700 and its journal and key at mode 600.

## Device and network checks

- **Windows ↔ Android.** An Android 15 emulator running the signed APK paired with a test host via a QR image. The test host loaded the actual journal and sync library extracted from the Windows x64 download. It listened only on Windows loopback through the emulator’s virtual gateway.
- **Android ↔ Android.** Two Android 15 emulators on a virtual Wi-Fi network retained their family pairing and languages while upgrading from 1.3.0 through the test builds and from 2.0.0 to 2.0.1. With a Chinese organizer and an English member, a shared limit of 18,000 RUB and an expense of 1,548.05 RUB left 16,451.95 RUB on both. The tests also covered a subscription edit while the organizer's screen was locked with background sharing enabled, and a shared shopping list.
- **Conflicting limits.** Two offline journals created different March budgets for the same category, with different capitalization. Both merged to one visible limit. Editing and deleting it left February intact. Importing the old backups did not bring the competing March records back. The phone UI showed the same combined spending in the chart and the category filter. A separate [three-client check](../PeerTests/Program.cs) kept a tablet client offline until after the edit, reconnected it and then deleted the limit from that client. The three encrypted journals converged and other budgets stayed intact.
- **Android lock and OCR.** During the 2.0 release cycle, a separate emulator rejected an unregistered simulated fingerprint. The enrolled fingerprint unlocked the journal and opened the pending task action after a cold launch. A synthetic receipt produced the expected total of 26.90 and date of 2026-09-22 on Android and Windows.
- **Optional relay.** Local ASP.NET Core integration tests covered private and family modes. Linux CI built the container, checked its health, rejected unauthenticated room creation, verified storage permissions and validated the Caddy configuration. Public DNS, HTTPS issuance and long-distance connections depend on the deployment. No public service is provided.

### From 1.3.0 to 2.0.1 on Android

On a separate Android 15 emulator, an in-place update from the signed 1.3.0 APK to the release APK retained the Spanish interface, a 376.94 RUB expense, one completed task with its note, and the 629.15 RUB subscription shown below. Android's system alarm list still contained exactly two reminders for that subscription, at 09:00 on January 2 and January 5, 2027, in the device time zone. This checks scheduling. Delivery still depends on the system.

The Android export dialog previously appended the extension twice. The release tests saved calendar, JSON, encrypted backup and license files with one extension. The calendar recorded the cancellation date and a three-day advance reminder. JSON was byte-identical to the original 1.3.0 export. An empty test profile rejected a wrong backup password and restored the records after the correct password and confirmation.

After the sync test below, a Windows test process using the packaged client opened the Android `.lumen` backup, imported it twice and reopened its encrypted journal. All six entries remained with no duplicates. One new task was added on Windows. The Android app imported this second encrypted backup with sync turned off. Only the new task, `PC backup`, was added. Neither reminder was duplicated.

<p align="center">
  <img src="../Preview/verification/android-before.png" width="30%" alt="Subscription and reminder dates in Lumen 1.3.0 in Spanish">
  <img src="../Preview/verification/android-updated.png" width="30%" alt="The same subscription in Lumen 2.0.1 after the in-place update">
  <img src="../Preview/verification/android-restored.png" width="30%" alt="Five tasks after importing an encrypted backup from the desktop">
</p>

### Shortcuts on a cold start

After a forced stop, the task and expense shortcuts could trigger an editor before the view had its first size. On Android this crashed during theme selection. [The regression test](../Tests/ShortcutTests.cs) reproduced the same exception by delaying layout. With [the fix](../Lumen/Storage/SecureRoot.cs), the action waits for a usable, unlocked view, runs once and preserves the draft on resize. The automated test covers task, expense, receipt, new subscription and subscription list actions. The release APK opened all four launcher shortcuts after separate forced stops on the upgraded Spanish profile.

<p align="center">
  <img src="../Preview/verification/android-shortcut-task.png" width="30%" alt="Task form after starting the app from the task shortcut">
  <img src="../Preview/verification/android-shortcut-expense.png" width="30%" alt="Expense editor after a separate cold start">
  <img src="../Preview/verification/android-shortcut-receipt.png" width="30%" alt="Receipt camera, photo and manual entry choices after a cold start">
</p>

### Android task previews

The direct route to Recents on Android 15 could leave Lumen visible in a live tile. The same test showed a blank cached tile when going via Home. The [activity](../Lumen.Android/MainActivity.cs) now covers the live view when it loses the top position. Android reports this [before the usual pause event](https://developer.android.com/reference/android/app/Activity#onTopResumedActivityChanged(boolean)). The [emulator test](../.github/scripts/android-recents.ps1) verified that the application was still resumed, the cover had the same dimensions as the app and the secure window flag was set. It then verified that the window regained focus and the cover went away.

With a PIN set, a separate cold task shortcut opened the lock screen. Entering the PIN opened the requested editor. The Android screen capture below shows both paths through Recents, then the lock screen after returning from Home.

<p align="center">
  <img src="../Preview/verification/android-live-preview.png" width="30%" alt="Android emulator capture of Recents immediately after leaving the journal">
  <img src="../Preview/verification/android-saved-preview.png" width="30%" alt="The saved Recents tile after first visiting Home">
  <img src="../Preview/verification/android-pin.png" width="30%" alt="Lumen requests the PIN after returning from Home">
</p>

To reproduce, open Lumen in the foreground on a disposable Android 15 emulator with the stock launcher. Supply its serial number from `adb devices`.

```powershell
pwsh -File .github/scripts/android-recents.ps1 -Serial emulator-5554
```

### One journal, two offline changes

The phone marked `PC 201` complete while the desktop host was offline. The host added `PC 201 #2`. When the connection returned, the desktop journal recorded the completed task and the phone displayed the new task. After a forced stop of the phone app, the host added `PC 201 #3`. Reopening Lumen restored the connection and the third task appeared without scanning another code. Disconnecting from the computer left the entries on both devices.

<p align="center">
  <img src="../Preview/verification/android-offline.png" width="30%" alt="Both tasks marked complete on the offline Android device">
  <img src="../Preview/verification/android-reconnected.png" width="30%" alt="After reconnecting, the completed tasks and the third task from the PC are visible">
  <img src="../Preview/verification/android-reopened.png" width="30%" alt="After reopening, a fourth task has arrived from the PC">
</p>

### Personal and shared subscriptions

The organizer added a second monthly subscription, Yandex Music, and left the family switch off. The phone showed both subscriptions for a total of 1,371.41 RUB a month and 16,456.92 RUB a year. After restarting the member's app and reconnecting, only Spotify Family appeared in the shared list. The member's own personal subscription and monthly total were unchanged.

<p align="center">
  <img src="../Preview/verification/android-private.png" width="32%" alt="Organizer's personal list showing Spotify Family and Yandex Music">
  <img src="../Preview/verification/android-shared.png" width="32%" alt="Member's shared list after reconnect showing only Spotify Family">
</p>

### When the organizer leaves the app

With background sync enabled on Android 15, the organizer removed Lumen from recent apps and turned the screen off. Android reported no Lumen activity or recent task and one running family service. A member added `Bread` to the shared shopping list and closed the app before the organizer returned. The item was already on the organizer’s phone when the app reopened.

Before the [Android fix](https://github.com/hetagdarchiev/Lumen/commit/367285990267f920a12d45e46045cdc933861c3e), the service could receive changes while the reopened screen showed an old member count. With the fix, the count changed from 0 to 1, back to 0 and then to 1 as the other phone joined, disconnected and rejoined. Checking off the purchase on the member's phone updated the organizer's list without a tap on that device. A member with view-only access could read the list but could not check an item or change the payment.

<p align="center">
  <img src="../Preview/verification/android-asleep.png" width="30%" alt="Organizer returns and sees Bread while the member is offline">
  <img src="../Preview/verification/android-rejoined.png" width="30%" alt="The connected member count automatically increases to one">
  <img src="../Preview/verification/android-live.png" width="30%" alt="The organizer sees that Bread was bought without refreshing the list">
</p>

A separate **Force stop** test stopped the organizer’s service. The other phone [showed the waiting state](../Preview/verification/android-disconnected.png) and hid the shared subscription. When the organizer reopened Lumen, the member automatically reconnected and saw only Spotify Family. The background setting does not override a forced stop, power management or iOS suspension.

### Shared budget

We reopened the shared budget on both phones after the update. Each device showed one 1,548.05 RUB expense and 16,451.95 RUB left from the monthly allowance. No personal ledger entries were included in those amounts.

<p align="center">
  <img src="../Preview/verification/android-home-budget.png" width="32%" alt="Organizer's shared budget in Chinese">
  <img src="../Preview/verification/android-member-budget.png" width="32%" alt="Matching family allowance and purchase on the member's phone">
</p>

### One charge, two devices

The member marked a 1,121.51 RUB bill as paid. The other phone recorded a reimbursement of 560.75 RUB. Both phones showed the member's remaining share of 560.76 RUB and the same payment status. The organizer's interface is in Simplified Chinese and the member's is in English. After the 2.0.1 upgrade, the member reversed the reimbursement while the organizer’s screen was asleep and the organizer’s family service was active. The organizer confirmed the change after unlocking the screen, then restored the reimbursement. When the organizer changed the status, the member's open payment form closed with a warning that the data had changed. Reopening the form showed the same status on both devices. These marks apply to one billing cycle. No money was transferred.

<p align="center">
  <img src="../Preview/verification/android-organizer.png" width="32%" alt="Chinese organizer screen showing the reimbursed share">
  <img src="../Preview/verification/android-member.png" width="32%" alt="English member screen showing the same charge and shares">
</p>

## iPhone and iPad

The [ARM64 Release build](https://github.com/hetagdarchiev/Lumen/actions/runs/52600450475/job/162764692614) completed on a Mac with Xcode 26.6. Both the app and the embedded WidgetKit extension passed `plutil` validation. The archives for the ARM64 device, ARM64 simulator and x64 simulator matched the GitHub Actions digests. Each contained an app and a widget for the expected CPU, localized system strings in all five languages, four app shortcuts and the `lumen-personal` URL scheme. The device and Apple Silicon simulator builds reported IL2104 for `Avalonia.DesignerSupport`. This is a trimming warning in a dependency. The unsigned device build has not been run on hardware. See [Apple signing](BUILD.md#iphone).

The iPhone 17 simulator on both [Apple Silicon](https://github.com/hetagdarchiev/Lumen/actions/runs/52600485201/job/162774114571) and [Intel](https://github.com/hetagdarchiev/Lumen/actions/runs/52600450475/job/162764692188) opened the dashboard, the task editor while Lumen was running and the expense editor after the process was terminated. A separate [SwiftUI sender](../.github/scripts/widget-links.swift) opened the same URLs as the widget. The [Xcode UI test](../.github/scripts/test-links.swift) handled the system confirmation. Apple Vision checked two visible labels per screen. In an earlier Intel run, some letters disappeared when Lumen returned to the foreground. After [refreshing the graphics cache on resume](../Lumen.iOS/ResumeSurface.cs), all six screenshots showed complete labels. The screenshots below come from the Apple Silicon run of 2.0.1. These checks cover URL handling and rendering. They do not simulate adding a widget to a physical phone.

<p align="center">
  <img src="../Preview/verification/iphone-home.png" width="30%" alt="iPhone simulator displaying the dashboard with a sample balance">
  <img src="../Preview/verification/iphone-task.png" width="30%" alt="iPhone simulator showing a blank task editor after the app resumed">
  <img src="../Preview/verification/iphone-expense.png" width="30%" alt="iPhone simulator showing the expense editor after a cold launch">
</p>

<a id="verify-download"></a>

## Check a download · Проверка файла

Open a terminal in the download folder. Pick the command for your computer and replace the example filename with the exact file you downloaded. For Android, check the APK on your computer before copying it to your phone. Compare all 64 characters with the line for that file in [SHA256SUMS.txt](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/SHA256SUMS.txt). If they differ, discard the download and get a fresh copy from the [release page](https://github.com/hetagdarchiev/Lumen/releases/tag/v2.1.0).

Откройте терминал в папке загрузок. Выберите команду для своей системы и подставьте имя скачанного файла. APK для Android можно проверить на компьютере перед переносом на телефон. Сравните все 64 символа со строкой своего файла в [SHA256SUMS.txt](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/SHA256SUMS.txt). Если есть отличия, не открывайте файл. Скачайте его заново со [страницы выпуска](https://github.com/hetagdarchiev/Lumen/releases/tag/v2.1.0).

| System · Система | Command · Команда |
| --- | --- |
| Windows PowerShell | `(Get-FileHash -LiteralPath .\Lumen-2.1.0-Windows-x64.exe -Algorithm SHA256).Hash.ToLowerInvariant()` |
| macOS | `shasum -a 256 Lumen-2.1.0-macOS-Apple-Silicon.zip` |
| Linux | `sha256sum Lumen-2.1.0-Linux-x64.tar.gz` |

## Packages from 2.0.1

[Android CI](https://github.com/hetagdarchiev/Lumen/actions/runs/52600378948/job/162764439319) finished with zero errors and AVA3001. The [Android project](../Lumen.Android/Lumen.Android.csproj) opts into an unstable font API to load the bundled CJK font. Check Chinese and Japanese text when upgrading Avalonia.

The Android APK uses the same signing certificate as 1.3.0. The installed package on both Android emulators matched the APK’s SHA-256 digest after the final upgrade. Both could still update repayment status. The v1, v2 and v3 signatures, native libraries for four ABIs, 16 KB alignment for 64-bit libraries and five packaged OCR models were checked. The signing certificate SHA-256 fingerprint is `529f0887e6317c0d15130d8b3f1c168fa66f70b49187adc74bfe7c3d246e3aef`. The hash of the APK itself is in [SHA256SUMS.txt](https://github.com/hetagdarchiev/Lumen/releases/download/v2.0.1/SHA256SUMS.txt).

All six desktop files passed structural checks for their target architectures, bundled application assembly, archive contents and executable permissions where applicable. All six contain the same `Lumen.dll` with SHA-256 `2b77c5b720b5d9fb4e361d78dae2131ed39bf666d593490c7648cdb187a5c0a3`. The [update check](../Lumen/Updates.cs) from the Windows x64 package correctly identified 1.3.0 while 2.0.1 was still a draft, using only the HTTP headers of the public GitHub release page.

The local files [Lumen-Guide-RU.txt](https://github.com/hetagdarchiev/Lumen/releases/download/v2.0.1/Lumen-Guide-RU.txt) and [THIRD-PARTY-NOTICES.txt](https://github.com/hetagdarchiev/Lumen/releases/download/v2.0.1/THIRD-PARTY-NOTICES.txt) matched the [guide](GUIDE.txt) and [component notices](../THIRD-PARTY-NOTICES.txt) in the repository byte for byte.

The SHA-256 digest of the local [SHA256SUMS.txt](https://github.com/hetagdarchiev/Lumen/releases/download/v2.0.1/SHA256SUMS.txt) before upload was `a86f9d8b49e2871d32b88f76ddb52fcdd6187d1b1033adc3faa542a5c2e28684`. The [download test](../.github/workflows/downloads.yml) uses this digest before checking each package.

### Downloads and upgrades

The checks used [the public 2.0.1 files](https://github.com/hetagdarchiev/Lumen/releases/tag/v2.0.1). On the local Windows test machine, an anonymous download of the Android APK, the guide, the component notices and the checksum list matched all four local originals. While 2.0.1 was a preview, the packaged update checker reported the stable version, 1.3.0. After promotion it reported **2.0.1** using the same [public release URL](https://github.com/hetagdarchiev/Lumen/releases/latest). GitHub’s public release metadata, URLs, sizes and SHA-256 digests matched all ten files.

All [eight download and upgrade jobs](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493) passed. They verified the checksum list and the downloaded package before launch. The six desktop packages completed **20 launches** of 2.0.1, including four with upgraded profiles. These launches are separate from the 547 checks above.

| Platform | x64 | ARM64 | Fresh profile checks per package |
| --- | --- | --- | --- |
| Windows | [x64](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493/job/162794986784) | [ARM64](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493/job/162794986658) | Two launches, native window, encrypted journal, same key, clean close |
| Linux | [x64](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493/job/162794986722) | [ARM64](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493/job/162794986945) | Four launches on X11, two empty profiles, different working directories, same key per profile, private file permissions |
| macOS | [Intel](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493/job/162794986803) | [Apple Silicon](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493/job/162794987141) | Two launches, native window, encrypted journal and the same key |

The [first Intel test](https://github.com/hetagdarchiev/Lumen/actions/runs/52607244725/job/162788071920) saw the first window and checked for the second only once, shortly after finding the pre-existing journal. The [updated check](../.github/scripts/launch.sh) waits for the specific process to show a window on each launch. The Intel runners still logged Skia shader compilation timeouts. [Apple Vision](../.github/scripts/check-mac-window.swift) detected at least two dashboard labels on both launches of the unchanged package, including on a [second Intel runner](https://github.com/hetagdarchiev/Lumen/actions/runs/52608062112/job/162790847655). On Apple Silicon, Vision also confirmed the dashboard on both launches. The visual check covers only the sample dashboard.

A [separate Intel run](https://github.com/hetagdarchiev/Lumen/actions/runs/52610084498/job/162797775601) also reported shader timeouts. Its [window-only check](../.github/workflows/mac-preview.yml) captured the sample dashboard after the first and second launches. The two 1,250 × 848 PNG files matched byte for byte (SHA-256 `875780f76cbdaae1299aa6da0212647fb4c076e107cd6aef4d69c883d9028488`). The artwork, both chart lines, labels, navigation and buttons were visible in the saved window.

[![The downloaded macOS app with a sample dashboard after launch](../Preview/verification/mac-intel.png)](../Preview/verification/mac-intel.png)

The [upgrade check](../.github/scripts/UpgradeTests/Program.cs) downloaded 1.3.0 and 2.0.1 on [Windows x64](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493/job/162794986170) and [Linux x64](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493/job/162794986707). Each 1.3.0 journal contained a test profile, a 45.67 transaction, a 789.01 subscription and a completed task in addition to the samples. After each of two launches of 2.0.1, the decrypted copy of the journal matched the original byte for byte. The check also confirmed the profile name, transaction and subscription amounts, task state and reuse of the key on restart.

## Boundaries

These checks use synthetic data. The two Android emulators ran with software rendering on a shared Windows host. Startup time varied with host load, especially when both were booting. The final two Android crash logs contained no Lumen crashes. These checks do not establish phone launch times, battery life, delivery timing on a particular carrier or router, or behavior under every manufacturer's background restrictions. Physical Android phones, a signed installation on iPhone or iPad, Face ID, actual store distribution, Windows publisher trust and Apple notarization remain outside this run. Keep independent backups. [Report an issue](https://github.com/hetagdarchiev/Lumen/issues/new?template=bug.yml) with invented records and no pairing keys, private files or QR images.

## Кратко о версии 2.0.1

Пройдено 547 проверок. Из них 534 выполнены локально. Ещё 11 проверяют обмен через HTTPS и WSS, две относятся к Linux. В число входят тесты журнала, сети, семейного доступа, сервера, интерфейса, нагрузки и интеграции с Windows. Снимки, повторы и ручные проверки в него не включены. В тесте на 20 000 записей повторное открытие и первый кадр без вывода окна заняли 1 095 мс, медиана переключения разделов составила 80 мс.

До публикации стабильной версии встроенная проверка обновлений показывала 1.3.0, после публикации — 2.0.1. Размеры и контрольные суммы всех десяти файлов выпуска совпали с локальными оригиналами.

На GitHub прошли [восемь проверок загрузки и обновления](https://github.com/hetagdarchiev/Lumen/actions/runs/52609261493). Шесть сборок для Windows, Linux и macOS на x64 и ARM64 запустили 20 раз. Четыре из этих запусков проверяли обновлённые профили. В Windows x64 и Linux x64 выполнено обновление с 1.3.0. После каждого из двух запусков 2.0.1 расшифрованная копия журнала побайтно совпала с исходной. На Mac с Intel первый тест преждевременно проверял наличие второго окна. После изменения проверки Vision распознала подписи при первом и повторном запуске на двух разных машинах. В журналах тестовых Mac с Intel остались сообщения о задержках при компиляции шейдеров Skia. В отдельной проверке на Intel [снимки окна](../Preview/verification/mac-intel.png) при первом и повторном запуске совпали побайтно. Фон, график, подписи и кнопки отображались полностью.

В Linux на чистом профиле воспроизведена ошибка поиска журнала при первом запуске. После исправления приложение четыре раза успешно открыло окно в двух новых профилях. При смене папки запуска остались прежние данные и ключ. [Перенос журнала из старой версии](LINUX.md#ru).

При обновлении с 1.3.0 прямо на 2.0.1 на Android сохранились язык, суммы, действие по подписке и оба системных напоминания. В Windows дважды импортировали зашифрованную копию с телефона. После перезапуска на месте остались шесть записей без дублей. В обратную сторону на телефон перенесли новую задачу через зашифрованный файл, предварительно отключив синхронизацию.

На двух эмуляторах Android 15 проверены обновление, обмен без ПК, доступ при блокировке экрана организатора с включённой службой, общий бюджет и покупки. Сумма 1 121,51 ₽ разделилась на 560,75 ₽ и 560,76 ₽. При изменении отметки о возврате долга на одном устройстве второе предупредило об изменении данных. После повторного открытия карточки статусы совпали. На телефоне организатора были две подписки. После перезапуска на втором телефоне в общем списке появился только Spotify Family. Подписка Yandex Music осталась личной. Для личного обмена использована библиотека из готового Windows EXE. После отключения связи на ПК и телефоне сохранили разные правки, оба устройства получили их после подключения. После полного завершения работы приложения на Android при следующем запуске пришла новая задача с ПК без повторного ввода кода. Отдельно проверены распознавание тестового чека и виртуальный отпечаток пальца. На Linux прошли ещё 11 проверок личного и семейного обмена по HTTPS и WSS через временный сервер с Caddy. В отдельных журналах проверены одновременное создание разных лимитов для одной категории без сети, их слияние, редактирование и восстановление из старых копий. Физические телефоны и публичный сервер не использовались.

Воспроизведён сбой при запуске задачи и расхода ярлыком до загрузки интерфейса. После исправления на обновлённом профиле Android проверены четыре ярлыка с отдельным завершением процесса перед каждым запуском. В список из 534 локальных проверок вошли пять сценариев быстрого запуска. Отдельно проверена защита живой карточки Люмена в недавних приложениях Android.

После удаления Люмена из недавних приложений и блокировки экрана организатора фоновая служба Android приняла новую покупку. Участник отключился до возвращения организатора. После повторного открытия список покупок и число участников обновлялись без касаний. В режиме просмотра отметить покупку или изменить оплату было нельзя. При принудительной остановке организатора служба выключилась, а второй телефон скрыл общую подписку до восстановления связи. В сборке Android осталось предупреждение AVA3001 о нестабильном API загрузки шрифта для китайского и японского языков.

Сборка ARM64 для iOS прошла без ошибок, с предупреждением IL2104 при удалении неиспользуемого кода в `Avalonia.DesignerSupport`. В симуляторе iPhone 17 на Mac с Apple Silicon и Intel открылись обзор, форма задачи при возврате из другого приложения и форма расхода после полного завершения процесса. После исправления отрисовки пропавшие буквы на Intel снова видны. Проверялись ссылки виджета через тестовое приложение. Для установки на физический iPhone и проверки Face ID нужны устройство и подпись Apple.
