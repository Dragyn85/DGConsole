# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).

## [0.0.3]
### Added
- `DGConsole` public API: `IsVisible`, `OnVisibilityChanged`, `Show`/`Hide`/`Toggle`, `Execute`.
- `ConsoleActionAttribute.Target` (`All` / `First`) and `ConsoleTargets.RegisterResolver` to choose which objects a MonoBehaviour command runs on.
- Window options: free the cursor while visible (default on), persist across scenes.
- `DGCONSOLE_DISABLE` scripting define to leave the console out of a build.

### Fixed
- A command with an unsupported parameter type no longer breaks the whole console (it is skipped with a warning).
- `@name` targeting added the GameObject instead of the component when the component wasn't on the first object with that name.
- Static commands were invoked with an internal object as the target.
- Exceptions from `async Task` commands were lost; they are now logged.
- Obsolete `FindObjectsOfType` warning (CS0618) in Unity 2023+.
- Duplicate generated `Runtime/ConsoleAction.cs` outside the assembly definition; the wrapper is now generated into `Runtime/Scripts`.
- The console's input actions stayed enabled after the window was destroyed.

## [0.0.2]
### Added
- Ability to add Commands to private / public / internal / Instance / Static Methods.
- Targeting methods in specific gameobjects.
- Command suggestion.
- Command history.
- Help to show all commands.
- Settings that is saved and exportable to other projects.

## [0.0.1]
### Added
- Console UI with message area and input field in a reziseable and movable window.
- Basic Commands to static methods with the ConsoleActionAttribute [ConsoleAction].

## [Unreleased]
### Added
- CHANGELOG.md
- Updated README.md
