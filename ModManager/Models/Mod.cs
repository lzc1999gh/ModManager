using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ModManager.Models
{
    public class Mod : INotifyPropertyChanged
    {
        private bool _enabled;
        public Mod()
        {
            _previewPaths.CollectionChanged += PreviewPaths_CollectionChanged;
        }

        public string Id { get; set; } = string.Empty;
        private string? _name;
        public string? Name
        {
            get => _name;
            set
            {
                if (_name == value) return;
                _name = value;
                OnPropertyChanged();
            }
        }

        private string? _filePath;
        public string? FilePath
        {
            get => _filePath;
            set
            {
                if (_filePath == value) return;
                _filePath = value;
                OnPropertyChanged();
            }
        }

        // 预览图路径列表（一个 mod 可有多张预览图）
        private ObservableCollection<string> _previewPaths = new ObservableCollection<string>();
        public ObservableCollection<string> PreviewPaths
        {
            get => _previewPaths;
            set
            {
                if (_previewPaths == value) return;
                _previewPaths.CollectionChanged -= PreviewPaths_CollectionChanged;
                _previewPaths = value ?? new ObservableCollection<string>();
                _previewPaths.CollectionChanged += PreviewPaths_CollectionChanged;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentPreviewPath));
            }
        }

        private string? _source;
        public string? Source
        {
            get => _source;
            set
            {
                if (_source == value) return;
                _source = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SourceDisplay));
            }
        }

        [JsonIgnore]
        public string SourceDisplay => string.IsNullOrWhiteSpace(Source) ? "无" : Source;

        // 详情中的 Ver 标签内容（如 Mod 适配的游戏版本），随 state.json 持久化
        private string? _version;
        public string? Version
        {
            get => _version;
            set
            {
                if (_version == value) return;
                _version = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(VersionDisplay));
            }
        }

        [JsonIgnore]
        public string VersionDisplay => string.IsNullOrWhiteSpace(Version) ? "无" : Version;

        private bool _isEditingName;
        [JsonIgnore]
        public bool IsEditingName
        {
            get => _isEditingName;
            set
            {
                if (_isEditingName == value) return;
                _isEditingName = value;
                OnPropertyChanged();
            }
        }

        [JsonIgnore]
        public string? OriginalNameDuringEdit { get; set; }

        [JsonIgnore]
        public bool IsEditingSource
        {
            get => _isEditingSource;
            set
            {
                if (_isEditingSource == value) return;
                _isEditingSource = value;
                OnPropertyChanged();
            }
        }
        private bool _isEditingSource;

        [JsonIgnore]
        public bool IsEditingVersion
        {
            get => _isEditingVersion;
            set
            {
                if (_isEditingVersion == value) return;
                _isEditingVersion = value;
                OnPropertyChanged();
            }
        }
        private bool _isEditingVersion;

        // INI 扫描幂等标记：记录上次 Populate 的目录；null 表示尚未扫描过（不随 state.json 持久化）
        [JsonIgnore]
        public string? IniScanFolder { get; set; }
        [JsonIgnore]
        public bool IniScanCompleted { get; set; }

        private string? _iniFilePath;
        public string? IniFilePath
        {
            get => _iniFilePath;
            set
            {
                if (_iniFilePath == value) return;
                _iniFilePath = value;
                OnPropertyChanged();
            }
        }

        [JsonIgnore]
        public ObservableCollection<IniFileInfo> IniFiles { get; } = new ObservableCollection<IniFileInfo>();

        [JsonIgnore]
        public ObservableCollection<IniFileInfo> ToggleIniFiles { get; } = new ObservableCollection<IniFileInfo>();

        private IniFileInfo? _selectedIniFile;
        [JsonIgnore]
        public IniFileInfo? SelectedIniFile
        {
            get => _selectedIniFile;
            set
            {
                if (_selectedIniFile == value) return;
                if (_selectedIniFile != null) _selectedIniFile.IsSelected = false;
                _selectedIniFile = value;
                if (_selectedIniFile != null)
                {
                    _selectedIniFile.IsSelected = true;
                    IniFilePath = _selectedIniFile.FilePath;
                    IniContent = _selectedIniFile.Content;
                }
                else
                {
                    IniFilePath = null;
                    IniContent = null;
                }
                OnPropertyChanged();
            }
        }

        private string? _iniContent;
        [JsonIgnore]
        public string? IniContent
        {
            get => _iniContent;
            set
            {
                if (_iniContent == value) return;
                _iniContent = value;
                OnPropertyChanged();
            }
        }

        private void PreviewPaths_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            OnPropertyChanged(nameof(CurrentPreviewPath));
        }

        private int _currentPreviewIndex;
        public int CurrentPreviewIndex
        {
            get => _currentPreviewIndex;
            set
            {
                int newVal;
                if (PreviewPaths == null || PreviewPaths.Count == 0)
                    newVal = 0;
                else
                    newVal = Math.Max(0, Math.Min(value, PreviewPaths.Count - 1));
                if (_currentPreviewIndex == newVal) return;
                _currentPreviewIndex = newVal;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentPreviewPath));
            }
        }

        // 当前显示的预览图路径（只读，供 View 绑定）
        public string? CurrentPreviewPath =>
            PreviewPaths != null && PreviewPaths.Count > 0
                && CurrentPreviewIndex >= 0 && CurrentPreviewIndex < PreviewPaths.Count
                ? PreviewPaths[CurrentPreviewIndex]
                : null;

        // 可选：文件大小（字节）
        public long Size { get; set; }
        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled != value)
                {
                    _enabled = value;
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}
