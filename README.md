<div align="center">

# YouTubeFixer

**Простая утилита для Windows 10/11, которая сама проверяет и чинит доступ к YouTube в один клик.**

Сделана специально так, чтобы ей мог пользоваться любой человек — без консоли, батников и сложных настроек.

[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6?style=flat-square&logo=windows&logoColor=white)](https://github.com/xDeVghost/YouTubeFixer/releases/latest)
[![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat-square)](https://github.com/xDeVghost/YouTubeFixer/releases/latest)
[![Latest Release](https://img.shields.io/github/v/release/xDeVghost/YouTubeFixer?style=flat-square&label=release&color=16A34A)](https://github.com/xDeVghost/YouTubeFixer/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue?style=flat-square)](LICENSE)

<br>

[![Скачать YouTubeFixer.exe](https://img.shields.io/badge/%E2%AC%87%EF%B8%8F%20%D0%A1%D0%9A%D0%90%D0%A7%D0%90%D0%A2%D0%AC-YouTubeFixer.exe%20(~250%20%D0%9A%D0%91)-16A34A?style=for-the-badge)](https://github.com/xDeVghost/YouTubeFixer/releases/latest/download/YouTubeFixer.exe)

[Все релизы и контрольные суммы (SHA-256)](https://github.com/xDeVghost/YouTubeFixer/releases/latest)

</div>

---

## Как пользоваться

1. **Скачайте** [`YouTubeFixer.exe`](https://github.com/xDeVghost/YouTubeFixer/releases/latest/download/YouTubeFixer.exe) (~250 КБ, не требует установки).
2. **Запустите** файл и подтвердите запрос администратора (UAC).
3. Если статус красный или жёлтый — нажмите **«Починить YouTube»** и просто подождите. Когда статус станет зелёным, окно можно закрыть: всё продолжит работать в фоне и включится само после перезагрузки ПК.

> Если на компьютере нет доступа к GitHub, достаточно положить рядом с `YouTubeFixer.exe` архив `zapret-discord-youtube-*.zip` — утилита распакует и настроит его локально.

---

## Возможности

- **Понятный интерфейс для обычного пользователя:** крупный статус (`Работает` / `Видео грузится плохо` / `Не работает` / `Нет интернета`), шкала прогресса, секундомер и чёткие подсказки на каждом шаге — видно, что программа работает, а не зависла.
- **Реальная проверка YouTube:** проверяет не только главную страницу, но и TLS 1.2/1.3, `youtu.be`, `redirector.googlevideo.com` и загрузку медиафайлов (ловит обрывы на 16–20 КБ). Отдельно проверяет общий интернет (`ya.ru`, `vk.com`).
- **Полная поддержка `zapret` v1 и v2:** сам находит папки и архивы `*zapret*.zip` любой версии (`winws.exe` и `winws2.exe` с Lua/GooglevideoWS), при необходимости переносит в чистый путь `C:\zapret\`, перебирает стратегии и ставит лучшую службой Windows (`AUTO_START`). Если локальных версий нет — скачивает свежий релиз [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) с GitHub.
- **Автоочистка конфликтов:** запускает службу `BFE`, включает `TCP timestamps`, удаляет конфликтующие службы обхода (`GoodbyeDPI`, старые `winws`/`winws2`/`ciadpi`), чистит зависший `WinDivert`, отключает старые автозапуски в `Run`/`Startup` (с резервной копией).
- **Умные фолбеки по очереди:**
  1. Диагностика и автоисправление конфликтов.
  2. Локальный `zapret` (дедупликация по версиям, автосоздание user-списков).
  3. Расширенные режимы `zapret`: `ipset` (`any` / `loaded`), отключение `QUIC` в браузерах, защищённый DNS `DoH` (1.1.1.1 / 1.0.0.1).
  4. Скачивание свежего релиза `zapret` с GitHub.
  5. Запасной обход **ByeDPI** (`ciadpi.exe`) с автозапуском и прямым доступом к российским сайтам и банкам.
  6. **VPN-ключ или подписка** на базе встроенного `sing-box` — поддержка `vless://` (TLS и Reality), `trojan://`, `ss://`, `vmess://`, `hy2://` / `hysteria2://`, а также ссылок на подписку (`http://` / `https://` в форматах plain-text, Base64 и `sing-box` JSON).
- **3 режима маршрутизации VPN:**
  - Только YouTube (остальные сайты напрямую)
  - Все зарубежные через VPN, российские напрямую *(рекомендуется, выбран по умолчанию)*
  - Весь интернет через VPN
- **Память по сетям:** распознаёт Wi-Fi / проводную сеть (SSID и шлюз) и запоминает последнюю рабочую стратегию — при повторном запуске в знакомой сети проверяет её первой за несколько секунд.
- **Полный откат в один клик:** кнопка **«Отключить обход и вернуть всё как было»** останавливает все процессы программы, удаляет службы/задачи, чистит конфиги VPN и возвращает исходные настройки прокси, QUIC и DNS.
- **Полная автономность и приватность:** один файл без сторонних DLL; внутрь `.exe` ничего личного не записывается. Все рабочие данные конкретного ПК хранятся отдельно в `C:\ProgramData\YouTubeFixer\`, поэтому `.exe` безопасно пересылать другим людям.

---

## О предупреждении Windows Defender (`Bearfoos.A!ml`)

Это небольшой **неподписанный** `.exe` без платного сертификата подписи кода, который управляет службами Windows, прокси и сетевыми настройками. Из-за этого облачная ML-эвристика Windows Defender иногда может ложно пометить его как `Trojan:Win32/Bearfoos.A!ml`.

Исходный код полностью открыт — вы можете проверить его и собрать `YouTubeFixer.exe` самостоятельно за пару секунд. Также желательно добавить папку `C:\zapret\` в исключения Defender (она нужна и для самого `winws.exe` / `WinDivert64.sys`).

---

## Самостоятельная сборка

Дополнительные SDK не нужны — используется встроенный в Windows компилятор `.NET Framework 4.8` (`csc.exe`, C# 5.0):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Готовый файл и его хэш появятся в:
- `release\YouTubeFixer.exe`
- `release\YouTubeFixer.exe.sha256`

---

## Структура проекта

```text
├── src/
│   ├── Program.cs              # Точка входа и встроенный самотест (--self-test)
│   ├── MainWindow.cs           # Интерфейс WPF (Fluent-стиль, простой UX)
│   ├── RepairOrchestrator.cs   # Поэтапная логика проверки, подбора и фолбеков
│   ├── SystemDiagnostics.cs    # Диагностика Windows и очистка конфликтов
│   ├── ZapretDiscovery.cs      # Поиск папок/архивов zapret и распаковка в C:\zapret
│   ├── ZapretEngine.cs         # Парсинг стратегий v1/v2 и управление службой zapret
│   ├── YouTubeTester.cs        # Проверка YouTube, медиа и скорости потока
│   ├── FallbackManager.cs      # QUIC, DoH, системный прокси, ByeDPI и полный откат
│   ├── SingBoxManager.cs       # Парсинг VPN-ключей/подписок и управление sing-box
│   ├── NetworkProfileStore.cs  # Определение сети и память рабочих стратегий
│   ├── GitHubDownloader.cs     # Загрузка zapret / ByeDPI / sing-box с GitHub
│   ├── AppStateStore.cs        # Состояние применённых изменений и логи
│   ├── ProcessRunner.cs        # Запуск внешних утилит с таймаутами
│   ├── Models.cs               # Модели данных
│   └── AssemblyInfo.cs         # Метаданные PE (версия, описание)
├── app.manifest                # Манифест UAC и PerMonitorV2 DPI
├── build.ps1                   # Скрипт генерации иконки и сборки
└── .github/workflows/release.yml
```

---

## Благодарности

- [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) — готовые стратегии zapret для Windows.
- [bol-van/zapret](https://github.com/bol-van/zapret) — ядро `winws` / `winws2`.
- [hufrea/byedpi](https://github.com/hufrea/byedpi) — запасной прокси `ciadpi.exe`.
- [SagerNet/sing-box](https://github.com/SagerNet/sing-box) — движок для подключения VPN-ключей и подписок.

## Лицензия

[MIT](LICENSE)
