using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DragynGames.Commands;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using DragynGames.Console.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace DragynGames.Console
{
    internal interface IConsoleUserInput
    {
        Vector2 GetScreenPosition();
        void Bind(INeedConsoleInput consoleWindow);
        void EnableControls(bool shouldReadInput);

        /// <summary>Stops reading input; called when the console window is destroyed.</summary>
        void Dispose();
    }

    internal interface INeedConsoleInput
    {
        void ToggleVisibility();
        void CycleHistoryCommandUp();
        void CycleHistoryCommandDown();
        void CycleSuggestionsUp();
        void CycleSuggestionsDown();
    }

    internal interface IUseScreenPosition
    {
        void SetInputReader(IConsoleUserInput inputReader);
    }


    internal class ConsoleWindow : MonoBehaviour, INeedConsoleInput
    {
        IConsoleUserInput _consoleUserInput;

        [Header("Visibility")] [SerializeField]
        private Canvas canvas;

        [SerializeField, Range(0, 1)] float visbleAlpha = 1;

        [Header("Behaviour")]
        [Tooltip("Unlock and show the cursor while the console is open, and restore the previous state when it closes.")]
        [SerializeField] bool freeCursorWhileVisible = true;

        [Tooltip("Keep this console alive across scene loads and destroy any other console that appears later.")]
        [SerializeField] bool persistAcrossScenes;

        private bool?          appliedVisible;
        private CursorLockMode cursorLockBeforeOpen;
        private bool           cursorVisibleBeforeOpen;

        [Space(10)] [Header("Message area")] [SerializeField]
        Transform windowContent;

        [SerializeField] TMP_Text      messagePrefab;
        [SerializeField] ScrollRect    scrollRect;
        [SerializeField] Image         backGround;
        [SerializeField] RectTransform window;


        [Space(10)] [Header("Commands")] [SerializeField]
        char[] commandPrefix;

        [SerializeField] Transform commandTipArea;

        TMP_InputField               inputField;
        [SerializeField] int         maxNumberOfTips = 5;
        [SerializeField] bool        visible;
        private          CanvasGroup canvasGroup;

        [SerializeField] Assembly[] assembly;
        CommandManager              commandManager;
        List<TMP_Text>              messageTexts = new();


        private Queue<string> lastInputs = new();
        private int           selectedLastCommand;
        private int           maxStoredInputs = 10;
        private string        currentInput;

        int          selectedSuggestionIndex = 0;
        List<string> currentSuggestions      = new List<string>();

        private ConsoleSettings _settings;

        private void Awake()
        {
#if DGCONSOLE_DISABLE
            // Release switch: add DGCONSOLE_DISABLE to the scripting defines to ship without the console.
            Destroy(gameObject);
#else
            Initialize();
#endif
        }

        private void Initialize()
        {
            if (persistAcrossScenes)
            {
                if (DGConsole.HasWindow)
                {
                    // A persistent console already exists (e.g. the scene with this prefab was loaded again).
                    Destroy(gameObject);
                    return;
                }

                DontDestroyOnLoad(gameObject);
            }

            DGConsole.Register(this);

#if ENABLE_INPUT_SYSTEM
            _consoleUserInput = new ConsoleWindowInputReader();
#else
            if(TryGetComponent(out ConsoleWindowLegacyInputReader legacyInputReader))
            {
                _consoleUserInput = legacyInputReader;
            }
            else
            {
                _consoleUserInput = gameObject.AddComponent<ConsoleWindowLegacyInputReader>();
            }
#endif
            _consoleUserInput.Bind(this);

            commandManager = new CommandManager();
            _settings = new ConsoleSettings();
            commandManager.RegisterObjectInstance(_settings);
            commandManager.RegisterObjectInstance(this);

            inputField = GetComponentInChildren<TMP_InputField>();
            canvasGroup = GetComponentInChildren<CanvasGroup>();
            SetVisability(visible);
            AddListeners();

            UpdateSettings();

            var size = _settings.GetSize();
            var position = _settings.GetPosition();
            if (size != Vector2.zero)
            {
                window.sizeDelta = size;
                window.anchoredPosition = position;
            }
        }

        private void Start()
        {
            var inputUsers = GetComponentsInChildren<IUseScreenPosition>();
            foreach (var inputUser in inputUsers)
            {
                inputUser.SetInputReader(_consoleUserInput);
            }
        }

        public void SetInputReader(IConsoleUserInput inputReader)
        {
        }

        private void OnDestroy()
        {
            DGConsole.Unregister(this);
            _consoleUserInput?.Dispose();

            // Destroyed as a duplicate before Awake finished its setup.
            if (_settings == null)
            {
                return;
            }

            _settings.OnSettingsChanged -= UpdateSettings;
            Application.logMessageReceived -= AddLogMessage;
        }

        internal bool IsVisible => visible;

        internal void SetVisible(bool isVisible) => SetVisability(isVisible);

        /// <summary>Runs a command line as if it was typed (without the command prefix) and returns the console's reply.</summary>
        internal string Execute(string commandLine)
        {
            if (commandManager.ExecuteMethod(commandLine, out CommandExecutionResult result))
            {
                return result.ReturnedObject?.ToString();
            }

            return result.ExecutionMessage;
        }

        [ConsoleAction("Clean", "Removes all messages from the console")]
        private void RemoveMessages()
        {
            foreach (var message in messageTexts)
            {
                Destroy(message.gameObject);
            }

            messageTexts.Clear();
        }

        private void UpdateSettings()
        {
            foreach (var text in messageTexts)
            {
                text.fontSize = _settings.GetTextSize();
            }

            backGround.color = _settings.GetBackgroundColor();
            visbleAlpha = _settings.GetAlpha();
            SetVisability(visible);

            if (_settings.ShouldPrintLogs)
            {
                Application.logMessageReceived -= AddLogMessage;
                Application.logMessageReceived += AddLogMessage;
            }
            else
            {
                Application.logMessageReceived -= AddLogMessage;
            }
        }

        private void AddLogMessage(string condition, string stacktrace, LogType type)
        {
            if (!Application.isPlaying)
                return;

            bool isAcceptedType = _settings.GetAcceptedLogTypes()[(int) type];
            bool shouldPrintStacktrace = _settings.GetAcceptedStackTraces()[(int) type];

            if (isAcceptedType)
            {
                PrintLogText(condition, type);
            }

            if (isAcceptedType && shouldPrintStacktrace)
            {
                PrintLogText(stacktrace, type);
            }
        }

        private void PrintLogText(string text, LogType type)
        {
            switch (type)
            {
                case LogType.Error:
                case LogType.Exception:
                case LogType.Assert:
                    AddMessage($"<color=red>{text}</color>");
                    break;
                case LogType.Warning:
                    AddMessage($"<color=yellow>{text}</color>");
                    break;
                case LogType.Log:
                    AddMessage(text);
                    break;
            }
        }

        private void AddListeners()
        {
            inputField.onSubmit.AddListener(inputField_OnSubmit);
            inputField.onValueChanged.AddListener(inputField_OnChanged);
            inputField.onDeselect.AddListener(HandleDeselect);
            inputField.onEndEdit.AddListener(HandleDeselect);
            _settings.OnSettingsChanged += UpdateSettings;
            GetComponentInChildren<Move>().OnMoveFinished += HandlePositionChange;
            GetComponentInChildren<Resize>().OnResizeFinished += HandlePositionChange;
        }

        private void HandlePositionChange()
        {
            _settings.SavePosition(window.anchoredPosition, window.sizeDelta);
        }

        private void HandleDeselect(string text)
        {
            RemoveTips();
        }

        void AddMessage(string message)
        {
            if (string.IsNullOrEmpty(message))
                return;

            TMP_Text newMessage = Instantiate(messagePrefab);
            newMessage.SetText(message);
            newMessage.fontSize = _settings.GetTextSize();
            newMessage.transform.SetParent(windowContent, false);
            messageTexts.Add(newMessage);

            if (_settings.ShouldScrollToBottom)
                StartCoroutine(ScrollToBottom());
        }

        IEnumerator ScrollToBottom()
        {
            yield return null;
            scrollRect.verticalNormalizedPosition = 0;
        }

        private void inputField_OnChanged(string input)
        {
            if (input.Length == 0 || !IsCommand(input))
            {
                RemoveTips();
                return;
            }
            else
            {
                commandManager.FindCommandsStartingWithAsync(input.TrimStart(commandPrefix));
            }

            selectedLastCommand = lastInputs.Count;
            currentInput = input;
            commandManager.GetSuggestions(input.TrimStart(commandPrefix), ShowAutocomplete);
        }

        private void inputField_OnSubmit(string consoleInput)
        {
            if (string.IsNullOrEmpty(consoleInput))
            {
                return;
            }

            inputField.SetTextWithoutNotify(string.Empty);
            inputField.ActivateInputField();

            if (IsCommand(consoleInput))
            {
                string command = consoleInput.Trim(commandPrefix);


                AddMessage(Execute(command));
            }
            else
            {
                AddMessage(consoleInput);
            }

            RemoveTips();
            ResetInputHistoryScroller(consoleInput);
        }

        private void ResetInputHistoryScroller(string consoleInput)
        {
            lastInputs.Enqueue(consoleInput); // Store the input
            while (lastInputs.Count > maxStoredInputs)
            {
                lastInputs.Dequeue(); // Remove the oldest input if there are more than 5
            }

            currentInput = "";
            selectedLastCommand = lastInputs.Count;
        }

        private bool IsCommand(string text)
        {
            if (commandPrefix.Length == 0) return true;

            bool isCommand = false;

            foreach (var prefix in commandPrefix)
            {
                if (text.StartsWith(prefix))
                {
                    isCommand = true;
                }
            }

            return isCommand;
        }

        public void ToggleVisibility()
        {
            SetVisability(!visible);
        }

        public void CycleHistoryCommandUp()
        {
            selectedLastCommand--;
            if (selectedLastCommand < 0)
            {
                selectedLastCommand = lastInputs.Count - 1;
                inputField.text = currentInput;
            }
            else
            {
                inputField.SetTextWithoutNotify(lastInputs.ElementAt(selectedLastCommand));
                inputField.caretPosition = inputField.text.Length;
            }
        }

        public void CycleSuggestionsDown()
        {
            selectedSuggestionIndex++;
            if (selectedSuggestionIndex >= currentSuggestions.Count)
            {
                selectedSuggestionIndex = 0;
            }

            string prefix = commandPrefix.Length > 0 ? commandPrefix[0].ToString() : "";
            inputField.SetTextWithoutNotify($"{prefix}{currentSuggestions[selectedSuggestionIndex]}");
            inputField.caretPosition = inputField.text.Length;
        }

        public void CycleSuggestionsUp()
        {
            selectedSuggestionIndex--;
            if (selectedSuggestionIndex < 0)
            {
                selectedSuggestionIndex = currentSuggestions.Count - 1;
            }

            string prefix = commandPrefix.Length > 0 ? commandPrefix[0].ToString() : "";
            inputField.SetTextWithoutNotify($"{prefix}{currentSuggestions[selectedSuggestionIndex]}");
            inputField.caretPosition = inputField.text.Length;
        }

        public void CycleHistoryCommandDown()
        {
            selectedLastCommand++;
            if (selectedLastCommand >= lastInputs.Count)
            {
                selectedLastCommand = 0;
                inputField.text = currentInput;
            }
            else
            {
                inputField.SetTextWithoutNotify(lastInputs.ElementAt(selectedLastCommand));
                inputField.caretPosition = inputField.text.Length;
            }
        }

        private void SetVisability(bool visible)
        {
            canvasGroup.alpha = visible ? Mathf.Max(visbleAlpha, 0.2f) : 0;
            canvasGroup.interactable = visible;
            canvasGroup.blocksRaycasts = visible;
            this.visible = visible;
            canvas.enabled = visible;
            _consoleUserInput.EnableControls(visible);

            if (visible)
            {
                StartCoroutine(ActivateInputfieldNextFrame());
            }

            // Settings refreshes call this with the same value; only a real open/close counts.
            bool changed = appliedVisible.HasValue && appliedVisible.Value != visible;
            appliedVisible = visible;
            if (!changed)
            {
                return;
            }

            if (freeCursorWhileVisible)
            {
                if (visible)
                {
                    cursorLockBeforeOpen = Cursor.lockState;
                    cursorVisibleBeforeOpen = Cursor.visible;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else
                {
                    Cursor.lockState = cursorLockBeforeOpen;
                    Cursor.visible = cursorVisibleBeforeOpen;
                }
            }

            DGConsole.RaiseVisibilityChanged(this, visible);
        }

        IEnumerator ActivateInputfieldNextFrame()
        {
            yield return null;
            inputField.SetTextWithoutNotify("");
            inputField.ActivateInputField();
        }

        private void ShowAutocomplete(List<SuggestionData> suggestionDatas)
        {
            RemoveTips();
            List<string> suggestions = suggestionDatas.Select(t => t.command).ToList();
            currentSuggestions = suggestions;
            selectedSuggestionIndex = -1;

            for (int i = 0; i < suggestionDatas.Count; i++)
            {
                string method = suggestionDatas[i].suggestionText;
                TMP_Text newTip = Instantiate(messagePrefab);
                newTip.SetText(method);
                newTip.transform.SetParent(commandTipArea, false);
                if (i == 5)
                {
                    break;
                }
            }

            int amountOfTime = suggestionDatas.Count > maxNumberOfTips ? maxNumberOfTips : suggestionDatas.Count;

            UpdateTipLayout(amountOfTime);
        }

        private void RemoveTips()
        {
            foreach (Transform tip in commandTipArea)
            {
                Destroy(tip.gameObject);
            }

            UpdateTipLayout(0);
        }

        private void UpdateTipLayout(int height)
        {
            var element = commandTipArea.GetComponent<LayoutElement>();
            element.preferredHeight = height * 100;
        }


        // private void OnValidate()
        // {
        //     var eventSystem = FindFirstObjectByType<EventSystem>();
        //     if (eventSystem == null)
        //     {
        //         GameObject go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        //     }
        // }
    }
}