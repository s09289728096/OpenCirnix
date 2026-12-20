using System;
using System.Collections.Generic;
using System.Text;
using static Cirnix.Global.Globals;

namespace Cirnix.Global
{
    public sealed class SaveFilePath : List<SavePath>
    {
        private readonly Dictionary<string, SavePath> _index = new Dictionary<string, SavePath>(StringComparer.Ordinal);
        private int _indexedCount = -1;

        public void Read()
        {
            Clear();
            string raw = Settings.SaveFilePath;
            if (string.IsNullOrEmpty(raw))
            {
                RebuildIndex();
                return;
            }

            string[] data = raw.Split(new[] { "∫" }, StringSplitOptions.None);
            if (data.Length <= 1)
            {
                RebuildIndex();
                return;
            }

            for (int i = 0; i < data.Length; i++)
            {
                switch (i % 3)
                {
                    case 0:
                        Add(new SavePath { path = data[i] });
                        break;
                    case 1:
                        this[i / 3].nameEN = data[i];
                        break;
                    case 2:
                        this[i / 3].nameKR = data[i];
                        break;
                }
            }

            RebuildIndex();
        }

        public void Save()
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < Count; i++)
            {
                if (i > 0) builder.Append("∫");
                builder.AppendFormat("{0}∫{1}∫{2}", this[i].path, this[i].nameEN, this[i].nameKR);
            }
            Settings.SaveFilePath = builder.ToString();
            RebuildIndex();
        }

        public void AddPath(string path, string nameEN, string nameKR = "")
        {
            int index = path == null ? -1 : path.IndexOf("CustomMapData", StringComparison.Ordinal);
            if (index == -1)
                throw new Exception(Locale.T("Global.SaveFiles.CustomMapDataMissing"));
            Add(new SavePath(path.Substring(index + 13), nameEN, nameKR));
            Save();
        }

        public string GetPath(int index)
        {
            if (index < 0 || index >= Count) return null;
            return this[index].path;
        }

        public string GetPath(string name)
        {
            SavePath entry = GetSavePath(name);
            return entry?.path;
        }

        public string GetFullPath(int index)
        {
            if (index < 0 || index >= Count) return null;
            return $"{DocumentPath}\\CustomMapData{this[index].path}";
        }

        public string GetFullPath(string name)
        {
            SavePath entry = GetSavePath(name);
            if (entry != null)
                return $"{DocumentPath}\\CustomMapData{entry.path}";
            return $"{DocumentPath}\\CustomMapData\\Unknown";
        }

        public bool RemovePath(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < Count; i++)
            {
                if (this[i].nameEN == name || this[i].nameKR == name)
                {
                    RemoveAt(i);
                    Save();
                    return true;
                }
            }
            return false;
        }

        public string ConvertName(string name, bool IsForcedEN = false)
        {
            SavePath entry = GetSavePath(name);
            if (entry == null) return null;

            if (entry.nameEN == name)
                return (string.IsNullOrEmpty(entry.nameKR) || IsForcedEN) ? entry.nameEN : entry.nameKR;
            if (entry.nameKR == name)
                return entry.nameEN;
            return null;
        }

        public SavePath GetSavePath(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (_indexedCount != Count)
                RebuildIndex();
            return _index.TryGetValue(name, out SavePath entry) ? entry : null;
        }

        private void RebuildIndex()
        {
            _index.Clear();
            for (int i = 0; i < Count; i++)
            {
                SavePath item = this[i];
                if (!string.IsNullOrEmpty(item.nameEN) && !_index.ContainsKey(item.nameEN))
                    _index[item.nameEN] = item;
                if (!string.IsNullOrEmpty(item.nameKR) && !_index.ContainsKey(item.nameKR))
                    _index[item.nameKR] = item;
            }
            _indexedCount = Count;
        }
    }

    public sealed class SavePath
    {
        /// <summary>
        /// Relative path starting with "\".
        /// </summary>
        public string path { get; set; }
        public string nameEN { get; set; }
        public string nameKR { get; set; }

        public SavePath() { }

        public SavePath(string path, string nameEN, string nameKR)
        {
            this.path = path;
            this.nameEN = nameEN;
            this.nameKR = nameKR;
        }
    }
}
