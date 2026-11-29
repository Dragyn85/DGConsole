![alttext](https://img.shields.io/badge/Unity%20version-2022-lightgrey&?style=for-the-badge&logo=unity&color=lightgray) ![alttext](https://img.shields.io/badge/O.S-Windiws%2011-lightgrey&?style=for-the-badge&color=purple)
# DGConsone
Add a console for your project that can be used for ex. debugging. 
* Run commands and execute code with text inputs.
* Easy to customise your own commands.
* Unity events hooked up to commands with individual tags.
* Get log messages inside the game.

#### Settings options
Use commands to change settings or you can easily change setting in the json file created in your Application.persistentDataPath after first use.

#### Quick start?
1. Import this package by downloading it and add it with the unity package manager or by adding a git repo
2. Add the GDConsole prefab to a scene
3. Mark your methdos with [ConsoleAction] attribute to add them as a command. Static methods and methods inside a Monobehaviour will work without further modification, methods inside other objects need a reference.
4. Press play and enter the command name in the console.

Look in the DemoScene for examples.

#### Creating commands
You can create your own commands easily.
Add [ConsoleAction] to any method in your scripts. 
You can also overwrite the name of the method and parameter aswell as adding a description
[ConsoleAction(Command = "command name", Description="command description", ParameterNames = new string[]{"param1","param2"}]

#### Type of methods
##### static
If your methods are static ones they work as soon a you mark them with the attribute.
##### MonoBehaviour
When executing a command that exists on a MonoBehaviour, the command runs on **every active object** with that component. Set `Target = ConsoleTargetMode.First` on the attribute to run it on the first one only:

`[ConsoleAction("heal", "Heal", Target = ConsoleTargetMode.First)]`

To decide the target yourself (for example "the local player" in a multiplayer game, where every player's copy has the same components), register a resolver:

`ConsoleTargets.RegisterResolver(typeof(PlayerInventory), () => new object[] { LocalPlayer.Inventory });`

You can specify a certain GameObject be enterint @gameobjectname when entering a command. The @ is for identifying that its a name and can be changed in the prefab.

Commands whose parameters can't be parsed from text (custom classes, `out`/`ref`) are skipped with a `[DGConsole]` warning; the rest of the console keeps working.

Commands returning a `Task` are not awaited by the console, but if the task fails its exception is logged.

##### instance method
If your method belongs to any other object you need to registrer that object in the CommandManager with RegisterObjectInstance(object) method. This will register the object to all commands related to this object.
#### Using the console from game code
`DGConsole` (namespace `DragynGames.Console`) gives game code access to the window:
* `DGConsole.IsVisible` and the `DGConsole.OnVisibilityChanged` event, e.g. to pause gameplay input while the player types.
* `DGConsole.Show()`, `Hide()`, `Toggle()`.
* `DGConsole.Execute("command args")` runs a command as if it was typed and returns the reply.

#### Options on the console window
* **Free Cursor While Visible** (on by default): unlocks and shows the cursor while the console is open and restores the previous state when it closes.
* **Persist Across Scenes**: keeps the console alive across scene loads and destroys duplicates.
* Add the scripting define `DGCONSOLE_DISABLE` to ship a build without the console (the window removes itself on start).

#### UI
The UI is a simple window with an input field and a message area, all configurations are made with commands or changing the settings.json file in the persistant data path.

Toggle visibilty with "§" or BackQuote, can be changed.

#### Credits
Based on parts of code from https://github.com/yasirkula/UnityIngameDebugConsole

