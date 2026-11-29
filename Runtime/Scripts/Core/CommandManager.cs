using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DragynGames.Commands
{
    public class CommandManager
    {
        private List<CommandInfo> sortedCommands = new List<CommandInfo>();
        private CommandTypeParser _commandTypeParser;
        private ConsoleBuiltInActions _consoleBuiltInActions;
        public CommandSystemSettings _settings = new CommandSystemSettings();
        private CachedMethodFinder cachedMethodFinder = new CachedMethodFinder();

        private CancellationTokenSource codeCompletionCancellationTokenSource;
        private int msForCodeCompletion = 150;


        public CommandManager(bool useBuiltInCommands = true)

        {
            _commandTypeParser = new CommandTypeParser();

            CommandMethodAssemblyFinder commandMethodAssemblyFinder = new CommandMethodAssemblyFinder();
            List<CommandDefinitionData> commandDefinitionDatas = commandMethodAssemblyFinder.SearchForCommands();
            foreach (var co in commandDefinitionDatas)
            {
                AddCommand(co.Parameters, co);
            }

            if (useBuiltInCommands)
            {
                _consoleBuiltInActions = new ConsoleBuiltInActions(this);
                _consoleBuiltInActions.AddHelpCommands();
            }
        }

        public void GetSuggestions(string commands, Action<List<SuggestionData>> callback)
        {
            // Cancel the previous task
            if (codeCompletionCancellationTokenSource != null)
            {
                codeCompletionCancellationTokenSource.Cancel();
                codeCompletionCancellationTokenSource.Dispose();
            }

            // Create a new CancellationTokenSource
            codeCompletionCancellationTokenSource = new CancellationTokenSource();

            // Check if the command contains '@'
            if (commands.Contains("@"))
            {
                // Split the command at '@'
                string[] parts = commands.Split('@');
                string commandWithoutAt = parts[0].Trim();
                string partialObjectName = parts.Length > 1 ? parts[1].Trim() : string.Empty;

                // Find matching methods
                var argumentsForCommand = CommandTypeParser.SplitIntoArgumentsForCommand(commandWithoutAt, out _, _settings.ObjectIdentifier);
                var matchingMethods = CachedMethodFinder.GetMatchingMethods(argumentsForCommand, sortedCommands, _settings.caseInsensitiveComparer);
                var methodToExecute = FindMatchingMethod(out _, argumentsForCommand, matchingMethods);

                if (methodToExecute != null)
                {
                    // Get game object names with the component type
                    Type componentType = methodToExecute.method.DeclaringType;
                    List<string> gameObjectNames = GetGameObjectNamesWithComponent(componentType, partialObjectName);

                    // Provide suggestions with the full command
                    List<string> suggestionStrings = gameObjectNames.Select(name => $"{commandWithoutAt} @{name}").ToList();
                    List<SuggestionData> suggestions = new List<SuggestionData>();
                    foreach (var suggestionString in suggestionStrings) 
                    {
                        SuggestionData suggestion = new SuggestionData
                        {
                            command = suggestionString,
                            suggestionText = suggestionString
                        };
                        suggestions.Add(suggestion);
                    }
                    callback(suggestions);
                    return;
                }
            }

            // Start a new task without awaiting it
            _ = cachedMethodFinder.GetCommandSuggestionsAsync(commands, sortedCommands,
                _settings.caseInsensitiveComparer, callback, msForCodeCompletion,
                codeCompletionCancellationTokenSource.Token);
        }

        public void RegisterObjectInstance(object consoleAction)
        {
            var instance = consoleAction;
            Type type = instance.GetType();

            List<MethodInfo> methodsInType = CommandMethodAssemblyFinder.GetInstanceMethods(type);

            foreach (var method in methodsInType)
            {
                sortedCommands.Where(t => t.method == method).ToList().ForEach(t => t.SetInstance(instance));
            }
        }

        private void AddCommand(
            string[] parameterNames, CommandDefinitionData commandDefinitionData)
        {
            var command = commandDefinitionData.Command;
            var method = commandDefinitionData.MethodInfo;
            if (string.IsNullOrEmpty(commandDefinitionData.Command))
            {
                Debug.LogError("Command name can't be empty!");
                return;
            }

            command = command.Trim();
            if (command.IndexOf(' ') >= 0)
            {
                Debug.LogError("Command name can't contain whitespace: " + command);
                return;
            }

            ParameterInfo[] parameters = method.GetParameters();

            // A command the console can't call (unsupported parameter type, out/ref) is skipped, so one bad
            // [ConsoleAction] never stops the rest of the console from starting.
            if (!TryGetParameterTypes(method, parameters, out var parameterTypes))
            {
                return;
            }

            string methodSignature = CreateMethodSignature(command, commandDefinitionData.Description,
                parameterNames, parameterTypes, parameters, out var parameterSignatures);

            var consoleMethodInfo = new CommandInfo(method, parameterTypes, command,
                methodSignature, parameterSignatures, commandDefinitionData.instance,
                commandDefinitionData.CommandType);

            var anyEqual = sortedCommands.Any(t => CommandMethodAssemblyFinder.AreMethodsEqual(t.method, method));

            if (anyEqual)
            {
                Debug.LogError($"Method {method.Name} already exists in the list of commands");
                return;
            }

            int commandIndex = FindCommandInfoIndex(consoleMethodInfo);
            sortedCommands.Insert(commandIndex, consoleMethodInfo);
        }

        public void AddCommand(string methodName, string description, Type ownerType,
            object instance, string[] parameterNames)
        {
            // Get the method from the class
            MethodInfo method = ownerType.GetMethod(methodName,
                BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Instance | BindingFlags.Static);
            if (method == null)
            {
                return;
            }

            CommandType commandType = CommandMethodAssemblyFinder.FindCommandType(method);
            ManualCommandCreationInfo info = new ManualCommandCreationInfo
            {
                description = description,
                instance = instance
            };

            CommandDefinitionData commandDefinitionData =
                new CommandDefinitionData(null, method, commandType, info);
            AddCommand(parameterNames, commandDefinitionData);
        }

        public void AddCommand(string command, string description, object callerObject, Delegate method,
            params string[] parameterNames)
        {
            // Get the method from the class
            MethodInfo methodInfo = method.Method;

            if (methodInfo == null)
            {
                Debug.LogError(method.Method.Name + " does not exist in " + method.Target.GetType());
                return;
            }

            // Get the delegate's parameter names
            var delegateParameterNames = methodInfo.GetParameters().Select(p => p.Name).ToArray();
            string[] finalParameterNames = new string[delegateParameterNames.Length];

            // If there are too few parameterNames, use the delegate's parameter names
            if (parameterNames.Length < delegateParameterNames.Length)
            {
                for (int i = 0; i < parameterNames.Length; i++)
                {
                    finalParameterNames[i] = parameterNames[i];
                }

                for (int i = parameterNames.Length; i < delegateParameterNames.Length; i++)
                {
                    finalParameterNames[i] = delegateParameterNames[i];
                }
            }
            else if (parameterNames.Length > delegateParameterNames.Length)
            {
                Debug.LogError("Too many parameter names for " + method.Method.Name);
                return;
            }
            else
            {
                finalParameterNames = parameterNames;
            }

            CommandType commandType = CommandMethodAssemblyFinder.FindCommandType(methodInfo);
            ManualCommandCreationInfo info = new ManualCommandCreationInfo
            {
                commandName = command,
                description = description,
                instance = callerObject
            };
            CommandDefinitionData commandDefinitionData =
                new CommandDefinitionData(null, methodInfo, commandType, info);
            AddCommand(finalParameterNames, commandDefinitionData);
        }


        public void RemoveCommand(Delegate method) => RemoveCommand(method.Method);

        public void RemoveCommand(MethodInfo method)
        {
            if (method != null)
            {
                for (int i = sortedCommands.Count - 1; i >= 0; i--)
                {
                    if (sortedCommands[i].method == method)
                        sortedCommands.RemoveAt(i);
                }
            }
        }

        public bool ExecuteMethod(string command, out CommandExecutionResult commandExecutionResult)
        {
            commandExecutionResult = new CommandExecutionResult();

            command = command.Trim();
            if (string.IsNullOrEmpty(command))
            {
                return false;
            }

            // "command @*" lists the objects the command could run on instead of running it.
            bool shouldFindObjects = command.Contains("@*");

            var argumentsForCommand = CommandTypeParser.SplitIntoArgumentsForCommand(command, out string targetObjectName, _settings.ObjectIdentifier);
            var matchingMethods = CachedMethodFinder.GetMatchingMethods(argumentsForCommand, sortedCommands, _settings.caseInsensitiveComparer);
            var methodToExecute = FindMatchingMethod(out var parameters, argumentsForCommand, matchingMethods);
            if (methodToExecute == null)
            {
                commandExecutionResult.ExecutionMessage = "Command not found";
                return false;
            }

            if (shouldFindObjects)
            {
                commandExecutionResult.ReturnedObject = GetGameObjectNamesWithComponent(methodToExecute.method.DeclaringType);
                return true;
            }

            var targets = new List<object>();
            switch (methodToExecute.commandType)
            {
                case CommandType.Invalid:
                    Debug.LogError("Invalid command type");
                    commandExecutionResult.ExecutionMessage = "Invalid command type";
                    return false;

                case CommandType.Static:
                    break;

                case CommandType.Instanced:
                    if (!methodToExecute.TryGetInstnace(out object instance))
                    {
                        commandExecutionResult.ExecutionMessage =
                            $"No instance registered for {methodToExecute.method.DeclaringType?.Name}. Call RegisterObjectInstance first.";
                        return false;
                    }

                    targets.Add(instance);
                    break;

                case CommandType.MonoBehaviour:
                    if (methodToExecute.method.IsStatic)
                    {
                        break;
                    }

                    if (!TryFindTargets(methodToExecute.method, targetObjectName, targets))
                    {
                        commandExecutionResult.ExecutionMessage = string.IsNullOrEmpty(targetObjectName)
                            ? $"No active {methodToExecute.method.DeclaringType?.Name} found"
                            : $"No {methodToExecute.method.DeclaringType?.Name} found on '{targetObjectName}'";
                        return false;
                    }

                    break;
            }

            if (targets.Count == 0)
            {
                // Static method: there is no target object.
                commandExecutionResult.ReturnedObject = Invoke(methodToExecute.method, null, parameters);
                return true;
            }

            foreach (object target in targets)
            {
                commandExecutionResult.ReturnedObject = Invoke(methodToExecute.method, target, parameters);
            }

            return true;
        }

        // Async commands are fire-and-forget; make sure their exceptions are not silently lost.
        private static object Invoke(MethodInfo method, object target, object[] parameters)
        {
            object returned = method.Invoke(target, parameters);
            if (returned is Task task)
            {
                task.ContinueWith(
                    t => Debug.LogException(t.Exception?.GetBaseException() ?? new Exception($"{method.Name} failed")),
                    TaskContinuationOptions.OnlyOnFaulted);
            }

            return returned;
        }

        /// <summary>
        /// Objects a MonoBehaviour command runs on. With "@name" only that object; otherwise a registered
        /// <see cref="ConsoleTargets"/> resolver if there is one, else every active object of the type, or only the first
        /// when the command says <see cref="ConsoleTargetMode.First"/>.
        /// </summary>
        private bool TryFindTargets(MethodInfo method, string targetObjectName, List<object> targets)
        {
            Type type = method.DeclaringType;

            if (!string.IsNullOrEmpty(targetObjectName))
            {
                Component component = FindComponentOnNamedObject(type, targetObjectName);
                if (component != null)
                {
                    targets.Add(component);
                }

                return targets.Count > 0;
            }

            if (ConsoleTargets.TryResolve(type, out IEnumerable<object> resolved))
            {
                foreach (object target in resolved)
                {
                    if (target != null)
                    {
                        targets.Add(target);
                    }
                }

                return targets.Count > 0;
            }

            bool firstOnly = false;
            foreach (ConsoleActionAttribute attribute in method.GetCustomAttributes<ConsoleActionAttribute>())
            {
                firstOnly |= attribute.Target == ConsoleTargetMode.First;
            }
            foreach (Object found in FindTargetType(type))
            {
                targets.Add(found);
                if (firstOnly)
                {
                    break;
                }
            }

            return targets.Count > 0;
        }

        private static Component FindComponentOnNamedObject(Type type, string objectName)
        {
            GameObject named = GameObject.Find(objectName);
            if (named != null && named.TryGetComponent(type, out Component direct))
            {
                return direct;
            }

            // GameObject.Find returns the first object with that name; another one with the same name may have it.
            foreach (Object found in FindTargetType(type))
            {
                if (found is Component component && component.gameObject.name == objectName)
                {
                    return component;
                }
            }

            return null;
        }


        private CommandInfo FindMatchingMethod(out object[] parameters, List<string> commandArguments,
            List<CommandInfo> matchingMethods)
        {
            CommandInfo methodToExecute = null;
            parameters = new object[commandArguments.Count - 1];
            string errorMessage = null;
            for (int i = 0; i < matchingMethods.Count && methodToExecute == null; i++)
            {
                CommandInfo methodInfo = matchingMethods[i];

                // Parse the parameters into objects
                bool success = true;
                for (int j = 0; j < methodInfo.parameterTypes.Length && success; j++)
                {
                    try
                    {
                        string argument = commandArguments[j + 1];
                        Type parameterType = methodInfo.parameterTypes[j];

                        object val;
                        if (CommandTypeParser.ParseArgument(argument, parameterType, out val))
                            parameters[j] = val;
                        else
                        {
                            success = false;
                            errorMessage = string.Concat("ERROR: couldn't parse ", argument, " to ",
                                GetTypeReadableName(parameterType));
                        }
                    }
                    catch (Exception e)
                    {
                        success = false;
                        errorMessage = "ERROR: " + e.ToString();
                    }
                }

                if (success)
                    methodToExecute = methodInfo;
            }

            return methodToExecute;
        }

        private static bool TryGetParameterTypes(MethodInfo method, ParameterInfo[] parameters, out Type[] parameterTypes)
        {
            parameterTypes = new Type[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                Type parameterType = parameters[i].ParameterType;
                if (parameterType.IsByRef)
                {
                    Debug.LogWarning($"[DGConsole] Skipped command {method.DeclaringType?.Name}.{method.Name}: " +
                                     "commands can't have 'out' or 'ref' parameters.");
                    return false;
                }

                if (CommandTypeParser.HasParserForType(parameterType) ||
                    typeof(Component).IsAssignableFrom(parameterType) ||
                    parameterType.IsEnum || CommandTypeParser.IsSupportedArrayType(parameterType))
                {
                    parameterTypes[i] = parameterType;
                    continue;
                }

                Debug.LogWarning($"[DGConsole] Skipped command {method.DeclaringType?.Name}.{method.Name}: parameter " +
                                 $"'{parameters[i].Name}' of type {parameterType} isn't supported.");
                return false;
            }

            return true;
        }

        private string CreateMethodSignature(string command, string description, string[] parameterNames,
            Type[] parameterTypes, ParameterInfo[] parameters, out string[] parameterSignatures)
        {
            string ms;
            StringBuilder methodSignature = new StringBuilder(256);
            parameterSignatures = new string[parameterTypes.Length];

            methodSignature.Append(command);

            if (parameterTypes.Length > 0)
            {
                methodSignature.Append(" ");

                for (int i = 0; i < parameterTypes.Length; i++)
                {
                    int parameterSignatureStartIndex = methodSignature.Length;

                    methodSignature.Append("[").Append(GetTypeReadableName(parameterTypes[i])).Append(" ").Append(
                        (parameterNames != null && i < parameterNames.Length &&
                         !string.IsNullOrEmpty(parameterNames[i]))
                            ? parameterNames[i]
                            : parameters[i].Name).Append("]");

                    if (i < parameterTypes.Length - 1)
                        methodSignature.Append(" ");

                    parameterSignatures[i] = methodSignature.ToString(parameterSignatureStartIndex,
                        methodSignature.Length - parameterSignatureStartIndex);
                }
            }

            if (!string.IsNullOrEmpty(description))
                methodSignature.Append(": ").Append(description);
            ms = methodSignature.ToString();
            return ms;
        }
        
        public string GetGameObjectNamesWithComponent(Type componentType)
        {
            List<string> gameObjectNames = new List<string>();
            string names = "";
            var objects = FindTargetType(componentType);
            foreach (var obj in objects)
            {
                if (obj is Component component)
                {
                    gameObjectNames.Add(component.gameObject.name);
                }
            }
            StringBuilder sb = new StringBuilder();
            foreach (var name in gameObjectNames)
            {
                sb.Append(name).Append(Environment.NewLine);
            }

            names = sb.ToString();

            return names;
        }
        public List<string> GetGameObjectNamesWithComponent(Type componentType, string partialObjectName)
        {
            List<string> gameObjectNames = new List<string>();
            var objects = FindTargetType(componentType);
            foreach (var obj in objects)
            {
                if (obj is Component component && component.gameObject.name.StartsWith(partialObjectName, StringComparison.OrdinalIgnoreCase))
                {
                    gameObjectNames.Add(component.gameObject.name);
                }
            }
            return gameObjectNames;
        }

        private int FindCommandInfoIndex(CommandInfo commandInfo)
        {
            string command = commandInfo.command;
            Type[] parameterTypes = commandInfo.parameterTypes;

            int commandIndex =
                CachedMethodFinder.FindFirstCommandIndex(command, sortedCommands.AsReadOnly(),
                    _settings.caseInsensitiveComparer);
            if (commandIndex < 0)
                commandIndex = ~commandIndex;
            else
            {
                int commandFirstIndex = commandIndex;
                int commandLastIndex = commandIndex;

                while (commandFirstIndex > 0 && _settings.caseInsensitiveComparer.Compare(
                           sortedCommands[commandFirstIndex - 1].command,
                           command, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0)
                    commandFirstIndex--;
                while (commandLastIndex < sortedCommands.Count - 1 && _settings.caseInsensitiveComparer.Compare(
                           sortedCommands[commandLastIndex + 1].command, command,
                           CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0)
                    commandLastIndex++;

                commandIndex = commandFirstIndex;
                for (int i = commandFirstIndex; i <= commandLastIndex; i++)
                {
                    int parameterCountDiff = sortedCommands[i].parameterTypes.Length - parameterTypes.Length;
                    if (parameterCountDiff <= 0)
                    {
                        commandIndex = i + 1;
                        if (parameterCountDiff == 0)
                        {
                            int j = 0;
                            while (j < parameterTypes.Length &&
                                   parameterTypes[j] == sortedCommands[i].parameterTypes[j])
                                j++;

                            if (j >= parameterTypes.Length)
                            {
                                commandIndex = i;
                                commandLastIndex--;
                            }
                        }
                    }
                }
            }

            return commandIndex;
        }

        private static Object[] FindTargetType(Type type)
        {
#if UNITY_2023_1_OR_NEWER
            return UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
#else
            return UnityEngine.Object.FindObjectsOfType(type,false);
#endif
        }

        public string GetTypeReadableName(Type type)
        {
            string result;
            if (ReadableTypes.TryGetReadableName(type, out result))
                return result;

            if (CommandTypeParser.IsSupportedArrayType(type))
            {
                Type elementType = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
                if (ReadableTypes.TryGetReadableName(elementType, out result))
                    return result + "[]";
                else
                    return elementType.Name + "[]";
            }

            return type.Name;
        }

        internal List<CommandInfo> GetMethods()
        {
            return sortedCommands;
        }

        public void FindCommandsStartingWithAsync(string trimStart)
        {
        }
    }

    internal enum CommandType
    {
        Invalid,
        Instanced,
        Static,
        MonoBehaviour
    }

    public struct CommandExecutionResult
    {
        public string ExecutionMessage;
        public object ReturnedObject;
    }

    public class CommandSystemSettings
    {
        public readonly char ObjectIdentifier = '@';
        public readonly CompareInfo caseInsensitiveComparer = new CultureInfo("en-US").CompareInfo;

        public CommandSystemSettings()
        {
        }

        public CommandSystemSettings(char objectIdentifier, CompareInfo compareInfo)
        {
            ObjectIdentifier = objectIdentifier;
            caseInsensitiveComparer = compareInfo;
        }
    }

    internal struct ManualCommandCreationInfo
    {
        public string commandName;
        public string description;
        public object instance;
    }
}