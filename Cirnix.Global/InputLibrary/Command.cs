using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Cirnix.Global
{
    // Command Tag
    public enum CommandTag
    {
        None = 0,    // null
        Default = 1, // !
        Chat = 2,    // -
        Cheat = 3    // @
    }

    public sealed class CommandComponent
    {
        // Trigger Elements
        public string CommandEng { get; private set; }
        public string CommandKor { get; private set; }
        public CommandTag Tag { get; private set; }
        public Action<string[]> Function { get; private set; }
        public Func<string[], Task> AsyncFunction { get; private set; }
        public bool IsAsync => AsyncFunction != null;

        // Description Elements
        public string Name { get; internal set; }
        public string Params { get; internal set; }
        public string Description { get; internal set; }

        internal CommandComponent(string commandEng, string commandKor, CommandTag tag, Action<string[]> function)
        {
            CommandEng = commandEng;
            CommandKor = commandKor;
            Tag = tag;
            Function = function;
        }

        internal CommandComponent(string commandEng, string commandKor, CommandTag tag, Func<string[], Task> asyncFunction)
        {
            CommandEng = commandEng;
            CommandKor = commandKor;
            Tag = tag;
            AsyncFunction = asyncFunction;
            Function = args =>
            {
                _ = InvokeAsyncSafe(args);
            };
        }

        public async Task InvokeAsync(string[] args)
        {
            if (AsyncFunction != null)
                await AsyncFunction(args).ConfigureAwait(false);
            else
                Function?.Invoke(args);
        }

        private async Task InvokeAsyncSafe(string[] args)
        {
            try
            {
                await AsyncFunction(args).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                LogManager.Write($"Command '{CommandEng}' failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                ExceptionSender.ExceptionSendAsync(ex);
            }
        }

        public bool CompareCommand(string text)
            => CommandEng.Equals(text, StringComparison.OrdinalIgnoreCase)
            || CommandKor.Equals(text, StringComparison.OrdinalIgnoreCase);
    }

    public sealed class CommandList : List<CommandComponent>
    {
        private const string NullCommandPlaceholder = "CirnixNullCommandMessage";
        private readonly object _indexLock = new object();
        private readonly Dictionary<CommandTag, Dictionary<string, CommandComponent>> _index =
            new Dictionary<CommandTag, Dictionary<string, CommandComponent>>();
        private int _indexedCount = -1;

        public void Register(string CommandEng, string CommandKor, Action<string[]> Function, CommandTag Tag = CommandTag.Default)
        {
            if (string.IsNullOrEmpty(CommandEng)) CommandEng = NullCommandPlaceholder;
            if (string.IsNullOrEmpty(CommandKor)) CommandKor = NullCommandPlaceholder;

            lock (_indexLock)
            {
                CommandComponent component = new CommandComponent(CommandEng, CommandKor, Tag, Function);
                Add(component);
                IndexComponent(component);
                _indexedCount = Count;
            }
        }

        public void RegisterAsync(string CommandEng, string CommandKor, Func<string[], Task> Function, CommandTag Tag = CommandTag.Default)
        {
            if (string.IsNullOrEmpty(CommandEng)) CommandEng = NullCommandPlaceholder;
            if (string.IsNullOrEmpty(CommandKor)) CommandKor = NullCommandPlaceholder;

            lock (_indexLock)
            {
                CommandComponent component = new CommandComponent(CommandEng, CommandKor, Tag, Function);
                Add(component);
                IndexComponent(component);
                _indexedCount = Count;
            }
        }

        public void SetLastDescription(string Name, string Params, string Description)
        {
            lock (_indexLock)
            {
                if (Count == 0) return;
                CommandComponent command = this[Count - 1];
                command.Name = Name;
                command.Params = Params;
                command.Description = Description;
            }
        }

        public bool Unregister(string command)
        {
            lock (_indexLock)
            {
                int removed = RemoveAll(item =>
                    string.Equals(item.CommandEng, command, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.CommandKor, command, StringComparison.OrdinalIgnoreCase));
                if (removed > 0) RebuildIndexLocked();
                return removed > 0;
            }
        }

        public bool TryGetCommand(string text, CommandTag tag, out CommandComponent command)
        {
            command = null;
            if (string.IsNullOrEmpty(text)) return false;

            lock (_indexLock)
            {
                if (_indexedCount != Count)
                    RebuildIndexLocked();

                if (_index.TryGetValue(tag, out Dictionary<string, CommandComponent> tagMap))
                    return tagMap.TryGetValue(text, out command);

                return false;
            }
        }

        public bool Execute(string rawCommand, CommandTag activeTag)
        {
            if (!ParseCommand(rawCommand, out string cmdName, out string[] args))
                return false;

            if (!TryGetCommand(cmdName, activeTag, out CommandComponent command))
                return false;

            try
            {
                command.Function?.Invoke(args);
                return true;
            }
            catch (Exception ex)
            {
                LogManager.Write($"Command '{cmdName}' failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                ExceptionSender.ExceptionSendAsync(ex);
                return false;
            }
        }

        public async Task<bool> ExecuteAsync(string rawCommand, CommandTag activeTag)
        {
            if (!ParseCommand(rawCommand, out string cmdName, out string[] args))
                return false;

            if (!TryGetCommand(cmdName, activeTag, out CommandComponent command))
                return false;

            try
            {
                await command.InvokeAsync(args).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                LogManager.Write($"Command '{cmdName}' failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                ExceptionSender.ExceptionSendAsync(ex);
                return false;
            }
        }

        private static bool ParseCommand(string rawCommand, out string cmdName, out string[] args)
        {
            cmdName = null;
            args = null;
            if (string.IsNullOrWhiteSpace(rawCommand)) return false;

            string trimmed = rawCommand.Trim();
            if (trimmed.Length == 0) return false;

            args = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (args.Length == 0) return false;

            cmdName = args[0];
            return true;
        }

        private void IndexComponent(CommandComponent component)
        {
            if (!_index.TryGetValue(component.Tag, out Dictionary<string, CommandComponent> tagMap))
            {
                tagMap = new Dictionary<string, CommandComponent>(StringComparer.OrdinalIgnoreCase);
                _index[component.Tag] = tagMap;
            }

            if (!string.IsNullOrEmpty(component.CommandEng) && !tagMap.ContainsKey(component.CommandEng))
                tagMap[component.CommandEng] = component;
            if (!string.IsNullOrEmpty(component.CommandKor) && !tagMap.ContainsKey(component.CommandKor))
                tagMap[component.CommandKor] = component;
        }

        private void RebuildIndexLocked()
        {
            _index.Clear();
            for (int i = 0; i < Count; i++)
            {
                IndexComponent(this[i]);
            }
            _indexedCount = Count;
        }
    }
}
