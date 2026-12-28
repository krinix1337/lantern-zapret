<div align="center">

<img src="https://raw.githubusercontent.com/krinix1337/lantern-zapret/master/_app/app.ico" width="100" height="100" alt="Lantern Logo">

# 🏮 Lantern

### Современный, легковесный и мощный GUI-менеджер для zapret (winws / winws2) и tg-ws-proxy

[![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/krinix1337/lantern-zapret)
[![.NET Framework](https://img.shields.io/badge/.NET_Framework-4.5+-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://github.com/krinix1337/lantern-zapret)
[![C# WPF](https://img.shields.io/badge/C%23-Pure_WPF-239120?style=for-the-badge&logo=csharp&logoColor=white)](https://github.com/krinix1337/lantern-zapret)
[![License: MIT](https://img.shields.io/badge/License-MIT-E0A845?style=for-the-badge)](LICENSE.txt)
[![Downloads](https://img.shields.io/github/downloads/krinix1337/lantern-zapret/total?style=for-the-badge&color=F28C28&logo=inno-setup&logoColor=white&label=%D0%97%D0%B0%D0%B3%D1%80%D1%83%D0%B7%D0%BE%D0%BA)](https://github.com/krinix1337/lantern-zapret/releases/latest)
[![Latest Release](https://img.shields.io/github/v/release/krinix1337/lantern-zapret?style=for-the-badge&color=00B4D8&label=%D0%A0%D0%B5%D0%BB%D0%B8%D0%B7)](https://github.com/krinix1337/lantern-zapret/releases/latest)

<br>

[**📥 Скачать установщик**](https://github.com/krinix1337/lantern-zapret/releases/latest) • [**📖 Руководство пользователя**](docs/guide.md) • [**🎨 Галерея тем**](docs/themes.md) • [**🧑‍💻 Исходный код**](_app)

<br>

<img src="docs/screenshot.png" width="920" alt="Главный интерфейс Lantern">

</div>

<br>

> [!IMPORTANT]
> **🛡️ Антивирус ругается — это вирус?** Нет. Это детект по поведению: неподписанный установщик Inno Setup, права администратора и драйвер **WinDivert** для обхода DPI. Исходники открыты, релиз собирается автоматически в [GitHub Actions](.github/workflows/release.yml).
>
> - Похожие срабатывания бывают у [zapret](https://github.com/bol-van/zapret), [zapret2](https://github.com/bol-van/zapret2), [WinDivert](https://github.com/basil00/Divert) и [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube), потому что движок и драйвер те же.
> - [Lantern-Setup.exe (v10.4.2)](https://www.virustotal.com/gui/file/3d65d2ffd67bc9d51d06b0154fd4a7a62f64427aca356bc3f7d759e177329e5c): **12 из 70** — эвристики и ML на неподписанный Inno Setup (`MalwareX-gen`, `Malware.AI`, `ObfuscatedPoly`, `UDS:DangerousObject`, `Artemis`, `Unsafe`); **58 из 70** угроз не находят (в т. ч. Microsoft, BitDefender, ESET, DrWeb). Метка `overlay` — блок установщика в конце `.exe`.
> - [Lantern.exe (v10.4.2)](https://www.virustotal.com/gui/file/2c9aefd3338593ca09102097e02051e806e7008ca618e0421f27795cdfd5ae83): **18 из 69** (включая Windows Defender `Trojan:Win32/Yomal!rfn`, `Generic.ml`, `ML.Attribute.HighConfidence`, `Malware.AI`, `Mal/Generic-S`, `Artemis`) — общие эвристики на неподписанный .NET-файл с правами администратора; **51 из 69** угроз не находят (в т. ч. Kaspersky, BitDefender, ESET, DrWeb).
> - Исключение **Windows Defender** приложение не добавляет само: в **Настройках → Антивирус и Защитник Windows** кнопка **«Открыть исключения»** копирует путь к папке и открывает «Безопасность Windows».
> - Контрольная сумма лежит рядом файлом `Lantern-Setup.exe.sha256` — сверить можно командой `Get-FileHash Lantern-Setup.exe` в PowerShell.

---

## 📌 О проекте

**Lantern** — это высокопроизводительная графическая оболочка для [zapret](https://github.com/bol-van/zapret) (`winws.exe`) и нового поколения [zapret2](https://github.com/bol-van/zapret2) (`winws2.exe` + Lua), драйвера `WinDivert` и локального Telegram-прокси [tg-ws-proxy](https://github.com/Flowseal/tg-ws-proxy) в среде Windows. Приложение берет на себя всю рутину управления обходом DPI-блокировок: запуск и остановку процессов, установку и мониторинг системной службы, тестирование доступности сервисов, умный подбор стратегий под вашего провайдера, подключение прокси к Telegram и фоновую защиту соединения.

> [!NOTE]
> Весь интерфейс написан на **чистом C# и WPF без использования тяжелых XAML-разметок**. Lantern напрямую использует проверенные BAT-стратегии zapret / zapret2 (включая Lua-скрипты `winws2`), динамически парсит аргументы запуска и не вмешивается во внутреннюю логику обхода.
> 
> *Дисклеймер*: Проект **Lantern (lantern-zapret)** является независимым Open Source приложением для обхода DPI в РФ и никак не связан с проектом Lantern VPN (getlantern.org).

---

## 🧭 Навигация по документации

| Раздел | Описание | Ссылка |
| :--- | :--- | :---: |
| 🏠 **Главная** | Обзор возможностей, установка и сборка из исходников | [Перейти](#-возможности) |
| 📖 **Руководство** | Полный разбор всех разделов, настроек, фильтров и службы Windows | [Открыть docs/guide.md](docs/guide.md) |
| 🎨 **Темы оформления** | Описание и скриншоты 5 встроенных тем (Dark, AMOLED, Light, Sunset, System24) | [Открыть docs/themes.md](docs/themes.md) |

---

## ✨ Возможности

```
  ⚡ Запуск в 1 клик       🔎 Тест соединений       🛠️ Служба Windows
  ┌─────────────────┐      ┌─────────────────┐      ┌─────────────────┐
  │ Старт, стоп и   │      │ Проверка HTTP,  │      │ Автозапуск      │
  │ рестарт движка  │ ───► │ TLS 1.2/1.3 и   │ ───► │ обхода вместе   │
  │ (20+ BAT / Lua) │      │ ICMP Ping       │      │ с системой      │
  └─────────────────┘      └─────────────────┘      └─────────────────┘
           │                        │                        │
           ▼                        ▼                        ▼
  ┌─────────────────┐      ┌─────────────────┐      ┌─────────────────┐
  │ Умный подбор по │      │ Интеграция с    │      │ 5 тем и палитры │
  │ ISP провайдера  │      │ TG-WS-Proxy     │      │ стиля System24  │
  └─────────────────┘      └─────────────────┘      └─────────────────┘
  🌐 Рекомендации          ✈️ Telegram Desktop       🎨 Персонализация
```

<br>

| Функция | Описание |
| :--- | :--- |
| ⚡ **Управление в один клик** | Мгновенный запуск, остановка и перезапуск `winws.exe` / `winws2.exe` с любой из готовых стратегий. |
| 🌐 **Умная рекомендация по ISP** | Автоопределение провайдера (Ростелеком, МТС, Билайн, МегаФон, Дом.ру, Теле2 и др.) с экспресс-тестом и предложением лучшей стратегии под ваш ТСПУ. |
| 🩺 **Диагностика и ремонт системы** | Тест DPI Freeze, очистка кэша всех редакций Discord в 1 клик, сброс зависшего драйвера WinDivert и аудит параметров Windows (BFE, системный прокси, TCP timestamps, AdGuard, VPN). Распознаются популярные VPN-клиенты: Happ, Amnezia, WireGuard, V2RayTun, Incy и другие. |
| 🔄 **Центр обновлений** | Отдельный раздел для компонентов zapret, TG-Proxy и Lantern: выбор канала обновлений (Стабильные / Pre-release `-rc` с возможностью отката на стабильную версию), версии, скорость и прогресс загрузки, проверка наличия и целостности файлов, восстановление повреждённых компонентов. Обновление проходит даже при запущенном обходе: `winws` / `winws2` останавливается, драйвер WinDivert выгружается, после замены обход запускается снова. |
| 🛡️ **Детект сторонних служб zapret** | Автоматическое распознавание служб zapret из других каталогов с кнопками бесшовного перехвата управления или корректного удаления. |
| 🎮 **Кастомные порты GameFilter** | Тонкая настройка диапазонов портов игрового трафика для стабильной работы онлайн-игр и голосовых каналов. |
| 🚀 **Быстрый бенчмарк стратегий** | Последовательный прогон стратегий с параллельной проверкой целей (до 8 потоков), сравнением доступности хостов и автовыбором лучшей. |
| ⭐ **Избранное стратегий** | Звёздочка на карточке выносит стратегию в отдельную секцию «Избранное» над общим списком; после групповой проверки все рабочие стратегии добавляются в избранное одной кнопкой. |
| 📄 **Отчёты проверок** | Результаты пакетной проверки и автоподбора сохраняются в `utils\test results` в том же формате, что у `service.bat`: цели, время, ошибки, аналитика и лучшая стратегия. |
| 🎧 **Надёжная проверка сервисов** | Честная проверка Discord, YouTube и хостов через браузерный стек `HttpWebRequest` с поддержкой VPN и фолбэком на `curl`. |
| 🛡️ **Защита от Windows Defender** | Добавление рабочей папки программы в исключения Защитника Windows (вручную, по кнопке в настройках) для предотвращения блокировки драйвера WinDivert. |
| 🛡️ **Служба Windows** | Бесшовная установка `winws.exe` / `winws2.exe` в качестве системной службы с автозапуском до входа пользователя. |
| ✈️ **Telegram Proxy** | Встроенное управление и автозапуск `tg-ws-proxy`, подключение прокси одним кликом, поиск клиентов (Telegram Desktop, AyuGram, 64Gram, Kotatogram) и отдельный раздел настроек с быстрым переходом. |
| 🎛️ **Гибкие фильтры и списки** | Переключение игрового фильтра (TCP / UDP), режима **YouTube WS** (`googlevideo`, zapret 2.0.0+) и списков IPSet; DNS-over-HTTPS включается в настройках в разделе «Безопасный DNS». |
| 📋 **Журнал реального времени** | Подробный цветной лог событий и вывода `winws` / `winws2` с автоскроллом, фильтрацией и быстрым копированием. |
| 🎨 **5 тем и подтемы System24** | Тёмная, AMOLED (честный true-black для OLED), Светлая, «Закат» и TUI-стиль **System24** (7 палитр от refact0r: default, Mocha, Tokyo Night, Nord, Rosé Pine, Everforest, Vencord) с быстрым переключением подтем в шапке. Плюс компактный режим, выбор шрифта (Google Sans, Unbounded, Onest, Golos Text, Literata) и акцентных цветов. |
| ⚙️ **Сброс настроек (Factory Reset)** | Полный сброс параметров приложения и очистка конфигураций до заводского состояния в 1 клик. |

---

## 🚀 Установка и первый запуск

1. Скачайте **`Lantern-Setup.exe`** со [страницы последнего релиза](https://github.com/krinix1337/lantern-zapret/releases/latest).
2. Запустите установщик и следуйте простым подсказкам мастера.
3. Запустите **Lantern** от имени администратора.
4. При первом старте, если компоненты не найдены, Lantern предложит скачать актуальную сборку `zapret` — загрузка начнётся после подтверждения.

> [!TIP]
> **Если Windows SmartScreen выдает предупреждение:**  
> Так как программа бесплатная и с открытым исходным кодом, у нее нет платного коммерческого сертификата Microsoft за $500+/год. Для запуска нажмите **«Подробнее» → «Выполнить в любом случае»**. Подлинность сборки всегда можно проверить по хэшу `Lantern-Setup.exe.sha256` из релиза.

> [!IMPORTANT]
> Для взаимодействия с сетевым драйвером **WinDivert**, создания системных служб и применения DNS-over-HTTPS требуются **права администратора**.

---

## 🧑‍💻 Сборка из исходного кода

Сборка Lantern не требует установки Visual Studio, MSBuild или сторонних пакетов. Достаточно встроенного в Windows компилятора `csc.exe` из поставки .NET Framework:

```bat
# Перейдите в каталог исходного кода
cd _app

# Запустите скрипт компиляции
build.cmd
```

Скрипт собирает `_app/Lantern.exe` и копирует его в корень репозитория как `Lantern.exe` — переименовывать вручную ничего не нужно.

<details>
<summary><b>📦 Сборка установщика через Inno Setup</b></summary>

Если вам требуется собрать единый инсталлятор `Lantern-Setup.exe`:
1. Установите [Inno Setup 6](https://jrsoftware.org/isdl.php).
2. Откройте файл `_installer/Lantern.iss`.
3. Нажмите кнопку **Compile** (или `Ctrl + F9`).
4. Готовый установщик будет сохранен в папке `_installer/`.

</details>

> [!NOTE]
> Компонентов движка (`bin/`, `lua/`, `lists/`, `utils/`, `general*.bat`) в репозитории
> нет — они перечислены в `.gitignore` и скачиваются приложением при первом
> запуске со страницы релизов
> [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube):
> при установке они попадают в `<папка программы>\zapret\`, при работе
> из исходников — в корень репозитория. Готовый установщик
> `Lantern-Setup.exe` и контрольная сумма `.sha256` тоже не хранятся в репозитории:
> их автоматически собирает workflow `Release` и публикует как ассеты релиза.

---

## 🗂️ Структура проекта

```text
lantern-zapret/
├── _app/               # 💻 Исходный код приложения на C# и WPF (Pure Code-behind)
│   ├── App.cs          # Точка входа, перехват ошибок, инициализация стилей
│   ├── Core.*.cs       # Системное ядро: процессы, сеть, стратегии, служба, конфиг
│   ├── View.*.cs       # Страницы интерфейса: Обзор, Стратегии, Проверка, Фильтры и др.
│   ├── Theme.cs        # Палитры и динамическая дизайн-система тем
│   ├── Loc.cs          # Двуязычная локализация (RU / EN)
│   ├── build.cmd       # Однострочный скрипт сборки через csc.exe
│   └── app.ico         # Фирменная иконка приложения
│
├── _installer/         # 📦 Конфигурация сборщика Inno Setup
│   └── Lantern.iss     # Сценарий генерации инсталлятора
│
├── docs/               # 📚 Документация и медиа-ресурсы
│   ├── guide.md        # Подробное иллюстрированное руководство пользователя
│   ├── themes.md       # Галерея и описание всех тем оформления
│   ├── screenshot.png  # Главный скриншот программы
│   ├── screens/        # Скриншоты разделов для руководства
│   └── themes/         # Скриншоты отдельных тем
│
└── .github/workflows/  # 🤖 Сборка релиза: установщик и файл контрольной суммы SHA256
```

---

## 🖥️ Системные требования

| Компонент | Минимальные требования |
| :--- | :--- |
| **Операционная система** | Windows 10 (версия 1809+) или Windows 11 (x64 / ARM64) |
| **Среда выполнения** | .NET Framework 4.5 или новее *(предустановлен в Windows 8 и новее)* |
| **Привилегии** | Права локального администратора *(для работы WinDivert)* |
| **Свободное место** | ~25 МБ на диске (включая компоненты zapret) |

---

## 🤝 Благодарности и используемые проекты

Разработка Lantern опирается на фундаментальные проекты сообщества по исследованию и обходу DPI:

- [**bol-van/zapret**](https://github.com/bol-van/zapret) — мультиплатформенный комплекс обхода DPI и утилита `winws`.
- [**bol-van/zapret2**](https://github.com/bol-van/zapret2) — новое поколение движка обхода DPI (`winws2`) с поддержкой Lua-сценариев, на базе которого строятся новые стратегии.
- [**Flowseal/zapret-discord-youtube**](https://github.com/Flowseal/zapret-discord-youtube) — оптимизированные конфигурации, списки и стратегии на базе `zapret` / `zapret2` для Discord и YouTube.
- [**Flowseal/tg-ws-proxy**](https://github.com/Flowseal/tg-ws-proxy) — решение для ускорения и проксирования Telegram Desktop.
- [**refact0r/system24**](https://github.com/refact0r/system24) — концепция и палитры темы оформления System24 (TUI-стиль, подтемы Mocha, Tokyo Night, Nord, Rosé Pine, Everforest).

---

<div align="center">

### ⚖️ Лицензия

Проект распространяется под свободной лицензией **MIT**. Подробности в файле [LICENSE.txt](LICENSE.txt).

<br>

**[⭐ Поставить звезду проекту на GitHub](https://github.com/krinix1337/lantern-zapret)**

<br>

<sub>Разработано с ❤️ для свободного и быстрого интернета.</sub>

</div>
