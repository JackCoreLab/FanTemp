using System.Linq;
using FanTemp.src.Core;
using System.Reflection;
using System.Collections.Generic;
namespace FanTemp.src.Core.Actions
{
    /// <summary>
    /// 封装所有修改 Settings 对象的逻辑。
    /// 支持草稿/提交 (Draft/Commit) 架构。
    /// 使用反射的简化版本。
    /// </summary>
    public static class SettingsChanger
    {
        /// <summary>
        /// 使用反射将草稿设置 (Draft) 合并到实时设置 (Live) 中。
        /// 保留在黑名单中定义的仅运行时属性。
        /// </summary>
        public static void Merge(Settings live, Settings draft)
        {
            if (live == null || draft == null) return;

            // 不应被草稿覆盖的属性黑名单 (运行时数据)
            //这些值由后台逻辑自动更新。如果不在黑名单中，当你打开设置窗口时（Draft 状态）它们可能已经发生了变化
            var runtimeProps = new HashSet<string>
            {
                
                // 其他运行时状态
                "LastAutoDisk",
                "ScreenDevice",
                
                // 流量统计 (累加值)
                "TotalUpload", "TotalDownload",
                "SessionUploadBytes", "SessionDownloadBytes",
                
                // 时间戳
                "LastAlertTime"
            };

            var props = typeof(Settings).GetProperties(BindingFlags.Public | BindingFlags.Instance);
            foreach (var p in props)
            {
                if (!p.CanWrite || !p.CanRead) continue;
                
                // 1. 跳过黑名单中的运行时属性
                if (runtimeProps.Contains(p.Name)) continue;
                
                // 2. 特殊处理集合类型
                if (p.Name == nameof(Settings.ManualCalibration))
                {
                    live.ManualCalibration = new(draft.ManualCalibration);
                    continue;
                }
                if (p.Name == nameof(Settings.Fans))
                {
                    live.Fans = draft.Fans.DeepClone();
                    continue;
                }
                if (p.Name == "MonitorItems")
                {
                    UpdateMonitorList(live, draft.MonitorItems, draft.HorizontalFollowsTaskbar);
                    continue;
                }
                if (p.Name == "PluginInstances")
                {
                    // 使用 JSON 序列化进行深拷贝，断开引用
                    var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(draft.PluginInstances);
                    live.PluginInstances = System.Text.Json.JsonSerializer.Deserialize<List<PluginInstanceConfig>>(json) ?? new List<PluginInstanceConfig>();
                    continue;
                }
                if (p.Name == "Thresholds")
                {
                    // 阈值是 Class 类型 (ThresholdsSet)，必须深拷贝
                    var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(draft.Thresholds);
                    live.Thresholds = System.Text.Json.JsonSerializer.Deserialize<ThresholdsSet>(json) ?? new ThresholdsSet();
                    continue;
                }
                // 3. 特殊处理字典类型
                 if (p.Name == "GroupAliases")
                {
                     live.GroupAliases = new Dictionary<string, string>(draft.GroupAliases);
                     continue;
                }

                // 3. 默认：直接复制
                // 处理所有 bool, int, string, enum 等类型
                var val = p.GetValue(draft);
                p.SetValue(live, val);
            }
        }

        /// <summary>
        /// 基于 UI 的工作列表更新目标 Settings 对象中的 MonitorItems 列表。
        /// 处理合并逻辑以保留动态属性 (如 DynamicLabel)。
        /// </summary>
        public static void UpdateMonitorList(Settings target, List<MonitorItemConfig> workingList, bool horizontalFollowsTaskbar)
        {
            if (target == null || workingList == null) return;

            target.HorizontalFollowsTaskbar = horizontalFollowsTaskbar;

            // 用工作列表的顺序与编辑值，保留运行中最新的动态标签和新增监控项。
            var liveMap = target.MonitorItems.ToDictionary(x => x.Key);
            var mergedList = new List<MonitorItemConfig>(target.MonitorItems.Count);
            var included = new HashSet<string>(target.MonitorItems.Count);
            foreach (var item in workingList)
            {
                if (!liveMap.TryGetValue(item.Key, out var liveItem)) continue;
                var copy = item.Copy();
                copy.DynamicLabel = liveItem.DynamicLabel;
                copy.DynamicTaskbarLabel = liveItem.DynamicTaskbarLabel;
                mergedList.Add(copy);
                included.Add(item.Key);
            }
            foreach (var item in target.MonitorItems)
                if (!included.Contains(item.Key)) mergedList.Add(item);
            target.MonitorItems = mergedList;
        }

        /// <summary>
        /// 在应用设置后，将 Live 环境的最新监控项（包含插件生成的新项）回写同步到 Draft。
        /// 必须处理深拷贝和动态属性的恢复。
        /// </summary>
        public static void RebaseDraftMonitorItems(Settings live, Settings draft)
        {
            if (live?.MonitorItems == null || draft == null) return;

            draft.MonitorItems = live.MonitorItems.ConvertAll(static item => item.Copy());
        }
        
        /// <summary>
        /// 向设置中添加新的插件实例。
        /// </summary>
        public static void AddPlugin(Settings target, PluginInstanceConfig plugin)
        {
            if (target == null || plugin == null) return;
            target.PluginInstances.Add(plugin);
        }

        /// <summary>
        /// 从设置中移除插件实例。
        /// </summary>
        public static void RemovePlugin(Settings target, PluginInstanceConfig plugin)
        {
            if (target == null || plugin == null) return;
            target.PluginInstances.Remove(plugin);
        }
    }
}
