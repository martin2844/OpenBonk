# Android says “invalid package” / «paquete no válido»

This message comes from Android's installer, before OpenBonk runs. The message
alone does not identify a cause; changing the game-data ZIP will not repair an
APK installation failure.

1. Download **OpenBonk.apk** from the [official releases](https://github.com/martin2844/OpenBonk/releases).
   Wait for the download to finish. Do not select GitHub's source ZIP, a mod ZIP,
   or the Steam game-data ZIP in the package installer.
2. Open that APK from Android's Files app. If prompted, allow that app to install
   unknown apps. Keep enough free storage for the download and installation.
3. If updating, use a newer official release over the existing installation.
   Do not uninstall to work around an error: that can delete progress. Export
   your profile first if the existing launcher opens.
4. OpenBonk requires Android 8 or later and an Android system that supports
   `arm64-v8a`. The phone's CPU model alone does not confirm the installed OS ABI.
5. If it still fails, report the full installer message, APK filename, release
   version, Android version, download source, and whether this is a first
   installation or an update. These details are missing from issue #65, so its
   root cause remains undiagnosed.

With an already authorized ADB connection, a developer can obtain a more precise
error without removing the app:

```sh
adb shell getprop ro.product.cpu.abilist
adb shell getprop ro.build.version.release
adb install -r /path/to/OpenBonk.apk
```

Record the `INSTALL_FAILED_*` result. A signature mismatch, a downgrade, an
unsupported ABI and a damaged APK require different remedies. Do not add flags
to bypass a downgrade or uninstall an existing app before backing up progress.

## Español

«Paquete no válido» es un error del instalador de Android; no permite determinar
la causa por sí solo. Descarga **OpenBonk.apk** desde las versiones oficiales,
espera a que termine y ábrelo desde Archivos. No intentes instalar el ZIP del
juego, un mod ni el código fuente. Si ya tienes OpenBonk, instala una versión
oficial más reciente encima y **no desinstales la anterior sin exportar tu
perfil**, porque podrías perder el progreso.

Para investigar el caso del Redmi Note 13 4G (#65), hacen falta la versión de
Android, la versión y nombre del APK, el enlace de descarga, el texto completo
del error y saber si es una instalación nueva o una actualización. Si utilizas
ADB, copia solamente el resultado de instalación y la lista de ABI; no publiques
archivos del juego ni datos personales.
