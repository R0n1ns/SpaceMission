# Рабочая инструкция для агентов Space Mission

Перед началом прочитать [план](PLAN.md), [проверки](GATES.md), [инструкции по ассетам](../Space_Mission_Agent_Instructions.txt) и [README](../README.md). Работать по одному назначенному этапу. Папка реализации — `Assets/_SpaceMission`. Все пути команд ниже отсчитываются от корня проекта в PowerShell.

## Быстрый старт и Kenney

Нужны Git LFS, Unity 6000.6.8f1 с Android Build Support, SDK, NDK и OpenJDK. Для первого клонирования выбрать пустой каталог с коротким латинским путём. Для существующей копии начать с проверки ветки.

```powershell
git lfs install
git clone https://github.com/R0n1ns/SpaceMission.git C:\Dev\SpaceMission
Set-Location C:\Dev\SpaceMission
git lfs pull
git lfs fsck
git status --short --branch
```

Открыть папку через Unity Hub, дождаться импорта. Для исходного прототипа открыть `Assets/_SpaceMission/Scenes/ARPrototype.unity`, нажать Play, выбрать платформу и «Проба без AR». Повторить для двух коридоров и антенны. Проверить 4/4, отмену и сброс. Выйти из Play Mode.

Четыре FBX и астронавт входят в Git LFS. Для дополнительных моделей открыть [Kenney Space Kit](https://kenney.nl/assets/space-kit) → Download или [страницу загрузки автора](https://kenney-assets.itch.io/space-kit/purchase) → **No thanks, just take me to the downloads** → скачать ZIP. Распаковать вне Assets, взять модели из `Models/FBX format`. Локальная поставка Space Kit 2.0 имеет [лицензию CC0](../Assets/_SpaceMission/Art/Kenney%20Space%20Kit%20License.txt). Сверить License.txt в скачанном архиве.

Имена исходников — `platform_large`, `corridor`, `corridor_corner`, `satelliteDish`. В проекте ищите `Art/Models/SM_Module_<имя>.fbx`. Для новой детали сохранить исходник, измерить габариты, назначить URP-материалы, сделать префаб с простым коллайдером и портами, обновить [инвентарь](../ArtPipeline/Documentation/AssetInventory.json) и [лицензии](../ArtPipeline/Documentation/LICENSES.md). Перемещать ассеты вместе с .meta. На отдельной сцене AssetValidation проверить размеры и нормали.

## Организация работы

1. Координатор выдаёт номер Gate, базовый SHA, владельца, разрешённые пути и проверяемый результат. Пример задачи — «G4a. Подключить две пары контактов. Изменять только префаб питания и его контроллер. Промах сохраняет верную пару. Приложить результаты USB-проверки».
2. Проверить `git status --short --branch` и `git log -1 --oneline`. При занятой копии сделать отдельное рабочее дерево от согласованной ревизии. Пример — `git worktree add -b feature/g4-power C:\Dev\SM-power main`. Назначить одного редактора общей сцены, одного владельца ProjectSettings. Остальные передают префабы и код. Изменения из другой копии попадут в тест только после интеграции.
3. Реализовать минимальный проверяемый шаг. Проверить успех, ошибку и повтор. Выполнить `git diff --check`, добавить конкретные файлы и их .meta, просмотреть `git diff --cached --stat`, сделать отдельный коммит. Не публиковать ключи подписи, личные данные тестировщиков и логи устройства.
4. Собрать из чистой копии коммита, выполнить Gate, добавить обезличенный отчёт отдельным коммитом. Отправить свою ветку через `git push -u origin HEAD`. Интегратор проверяет совместную сборку после слияния. Передать SHA, пути, статус, известные дефекты и следующий шаг.

## Unity MCP

- Установить uv, открыть проект и окно **Window → MCP for Unity**, запустить локальный HTTP-сервер и сессию. Сверить URL с сервером unityMCP в Codex. На исходной машине использовался `http://127.0.0.1:9090/mcp`. После изменения настроек переподключить клиент.
- Обнаружить доступные инструменты и схемы текущего сервера. Прочитать `mcpforunity://instances`, при нескольких экземплярах выбрать нужный через `set_active_instance`. Сверить путь в `mcpforunity://project/info`, затем `mcpforunity://editor/state`. Дождаться `ready_for_tools`, окончания компиляции и перезагрузки домена. При разрыве соединения повторно проверить состояние до повтора операции.
- Проверить активную сцену, несохранённые изменения и иерархию через `manage_scene`. Работать с назначенной сценой в Edit Mode. Перед созданием объекта искать его через `find_gameobjects`. Для компонентов, префабов и ассетов использовать доступные операции `manage_components`, `manage_prefabs`, `manage_asset`. Сохранять только собственные изменения. Для проверки ссылки сравнить сериализованные поля с префабом после повторного открытия.
- После C# дождаться импорта и прочитать `read_console` с типом error. Запустить `manage_editor` с действием play, проверить HUD и фактический результат жеста или клика. Зафиксировать состояние до и после. Снять Game View через `manage_camera`, если доступно. Завершить действием stop, повторно проверить состояние и консоль. При недоступном мосте пометить проверку редактора как невыполненную и диагностировать сервер отдельно.
- Разрешения камеры, удержание якоря, удобство жестов и FPS проверять на телефоне. Результат Play Mode записывать отдельно.

## Сборка и USB на каждом Gate

Для повторяемой сборки закрыть экземпляр Unity, работающий с этой копией, после сохранения своих изменений. Проверить **ASCII-путь**, включая родительские папки. В чистом клоне до G1 сборщик выбирает ARPrototype. При переходе на MissionAR обновить `ScenePath` в сборщике и проверить стартовую сцену в APK. Для профилирования использовать отдельную Development Build с Autoconnect Profiler через Build Profiles. Для финала использовать штатный сборщик.

```powershell
$editor = 'C:\Program Files\Unity\Hub\Editor\6000.6.8f1\Editor'
$android = "$editor\Data\PlaybackEngines\AndroidPlayer"
$adb = "$android\SDK\platform-tools\adb.exe"
$env:JAVA_HOME = "$android\OpenJDK"
$apk = 'Builds/Android/SpaceMission.apk'
$project = (Get-Location).Path
if ($project -match '[^\x00-\x7F]') { throw 'Use an ASCII project path' }
if (git status --porcelain) { throw 'Use a clean checkout for acceptance' }
git rev-parse HEAD
New-Item -ItemType Directory -Force Logs | Out-Null
$started = [DateTime]::UtcNow
$arguments = @('-batchmode','-quit','-buildTarget','Android','-projectPath',
    ('"' + $project + '"'),'-executeMethod','SpaceMissionAndroidBuild.Build',
    '-logFile',('"' + $project + '\Logs\Android-Gate.log"'))
$build = Start-Process "$editor\Unity.exe" -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($build.ExitCode -ne 0 -or !(Test-Path $apk)) { throw 'See Logs/Android-Gate.log' }
if ((Get-Item $apk).LastWriteTimeUtc -lt $started) { throw 'Stale APK' }
& "$android\SDK\build-tools\36.0.0\apksigner.bat" verify --verbose $apk
if ($LASTEXITCODE) { throw 'APK verification failed' }
Get-FileHash $apk -Algorithm SHA256
& $adb devices -l
```

Если APK передан по ссылке, скачать его на тестовый компьютер, сверить SHA-256 с отчётом и указать этот путь в `$apk`. Git-клон содержит исходники. Двоичный APK передавать отдельно. При отсутствии телефона сохранить **PENDING DEVICE TEST**. При `unauthorized` тестировщик разблокирует телефон, включает USB-отладку и подтверждает доверие к компьютеру. При `offline` переподключить кабель передачи данных. Повторить список устройств. Для нескольких телефонов выбрать конкретный серийный номер локально.

```powershell
$serial = Read-Host 'Serial from adb devices'
if ((& $adb -s $serial get-state) -ne 'device') { throw 'Device unavailable' }
& $adb -s $serial shell getprop ro.product.model
& $adb -s $serial shell getprop ro.build.version.sdk
& $adb -s $serial shell pm path com.google.ar.core
& $adb -s $serial install -r $apk
if ($LASTEXITCODE) { throw 'Install failed' }
$app = 'com.r0n1ns.spacemission'
& $adb -s $serial shell am force-stop $app
& $adb -s $serial shell monkey -p $app -c android.intent.category.LAUNCHER 1
$gameProcess = & $adb -s $serial shell pidof -s $app
if (!$gameProcess) { throw 'Check startup and Android logs' }
& $adb -s $serial logcat --pid=$gameProcess -v threadtime -d > Logs/Android-startup.log
```

Проверить окно игры и доступ к камере вместе с тестировщиком. Провести соответствующий [сценарий Gate](GATES.md), повторить выгрузку журнала после теста. Проверить `AndroidRuntime`, исключения Unity и состояние ARSession. При конфликте подписей остановиться и согласовать удаление старого приложения с владельцем. Для G9 проверить повторный запуск после закрытия, отключить кабель и пройти миссию автономно.
