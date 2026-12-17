using System.Text.Json.Serialization;

namespace ExitEcho.App;

[JsonSerializable(typeof(System.Collections.ObjectModel.ObservableCollection<HistoryEntry>))]
[JsonSerializable(typeof(List<HistoryEntry>))]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(IgnoreStore.Document))]
[JsonSerializable(typeof(string[]))]
internal partial class TrayJson : JsonSerializerContext { }
