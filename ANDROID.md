# Квинта для Android

[Скачать Kvinta.apk](https://github.com/RayStar-k/Kvinta/releases/latest/download/Kvinta.apk) для Android 7.0 (API 24) и новее. Файл содержит среду .NET и подходит для ARM64 и x86-64. Приложение работает локально.

## Первый запуск

**Квинта** открывает последовательность C, G, Am, F. Нажмите **Играть**, затем попробуйте выбрать инструмент или ритм. Нажатие на сектор круга добавляет аккорд, удержание открывает варианты. Меню **•••** позволяет сохранить и открыть JSON, экспортировать WAV или MIDI. Черновик сохраняется при сворачивании приложения.

<img src="https://raw.githubusercontent.com/RayStar-k/Kvinta/v1.0.0/docs/android.png" alt="Квинта на Android 15" width="320">

## Сборка

Проект [Kvinta.Android](src/Kvinta.Android) использует нативные элементы Android и общие библиотеки C#. Десктопное решение можно собирать отдельно без Android SDK.

Для сборки под Linux нужны .NET 10 SDK с рабочей нагрузкой Android, JDK 21, Android SDK Platform 36, Build Tools 36.0.0, Platform Tools и OpenSSL. Если SDK установлены вне стандартных путей, задайте `JAVA_HOME` и `ANDROID_HOME`. Установите рабочую нагрузку командой `dotnet workload install android`, если она отсутствует.

Из корня репозитория выполните

```sh
./publish-android.sh
cd artifacts/android
sha256sum -c SHA256SUMS
```

Скрипт собирает `Kvinta.apk` и проверяет его подпись и выравнивание. При первой сборке создаёт ключ `Kvinta.p12` и пароль `Kvinta.pass` в `~/.local/share/mobile-signing` (или в `$XDG_DATA_HOME/mobile-signing`). Для другого пути задайте `APK_KEY_DIR`. Храните оба файла вне репозитория. Чтобы обновить приложение без удаления установленной версии, подпишите новый APK тем же ключом. У самостоятельно собранной версии и готового релиза ключи обычно различаются.

Для установки через ADB выполните из папки с APK

```sh
adb install -r Kvinta.apk
```
