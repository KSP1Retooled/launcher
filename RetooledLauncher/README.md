# KSP Retooled Launcher

This is the launcher for KSP Retooled. It allows you to install, update, or
uninstall the releae patch files into an existing stock KSP 1.12.5 install.

The settings window (the gear button) has a "Launch arguments" field.
Whatever is typed there is passed to the game on its command line when you press Play.
Arguments are separated by spaces; put double quotes around one that contains a space.

The launcher generates logs, which are both fed to the in-app log, and to a file on your disk.

- Windows: `%APPDATA%\Retooled\Launcher\logs\`
- MacOS: `~/Library/Application Support/Retooled/Launcher/logs/`
- Linux: `~/.local/share/Retooled/Launcher/logs/` (if not there, check what your `$XDG_DATA_HOME` is configured to)

Log severities are controlled from the [appsettings.json](./appsettings.json) in your install folder.
If you need to modify log severities to diagnose an issue, change them in here. The supported severities are:
- Vebose
- Debug
- Information
- Warning
- Error
- Fatal

As much as possible, the launcher should have full separation of concerns from the core of the project.
While this isn't fully the case in the current implementation (current work is ongoing to fix that),
anything needed by the ViewModels should be fed via dependency injection through interfaces where relevant.

As a general rule:
- Views should not be aware of their view models, vice-versa
- Views should have *as little* code-behind as possible. It's not always fully possible, but should avoided as much as possible
- ViewModels should not create or fetch any services or helpers, they should be given to them via dependency injection
- When possible or needed, create design-time view models
- View models should be as "dumb" as possible, they should mostly be the middle man between the view and the model (services, usually), avoid complex behaviour in view models
- Avoid overly large views, if something is getting too complex, break it up into smaller `UserControl`s

Usage of logging is highly encouraged to keep track of the functionality of the Launcher, don't be shy!

This package is the UI package. The core operations are in `RetooledLauncher.Core`.
