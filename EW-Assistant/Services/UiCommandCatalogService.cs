using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EW_Assistant.Services
{
    /// <summary>
    /// 图像命令联调所用的命令目录，固定由源码维护，不落地到本地配置文件。
    /// </summary>
    public static class UiCommandCatalogService
    {
        public static JObject BuildCatalog()
        {
            return new JObject
            {
                ["version"] = "ui.command.catalog.v2",
                ["source"] = "code",
                ["selectionRules"] = new JArray
                {
                    "当 goal 表示打开桌面图标、文件资源项、文件夹或“此电脑”等资源对象时，优先使用 mouse.move_double_click。",
                    "当目标是普通按钮、标签页、任务栏按钮、开始菜单项、网页链接或单击即可触发的控件时，优先使用 mouse.move_click。",
                    "当 goal 表示弹出上下文菜单、右键菜单或更多操作时，优先使用 mouse.move_right_click。",
                    "当当前只是人工预览落点、悬停确认位置，且不希望触发任何动作时，使用 mouse.move。"
                },
                ["commandTypes"] = new JArray
                {
                    new JObject
                    {
                        ["name"] = "mouse",
                        ["enabled"] = true,
                        ["description"] = "屏幕坐标鼠标命令。",
                        ["operationSelectionHint"] = "优先根据目标对象语义选择 operation：打开资源对象偏双击；按钮/任务栏/菜单项偏单击；上下文菜单偏右击；纯预览偏移动。",
                        ["operations"] = new JArray
                        {
                            BuildMouseOperation(
                                "move",
                                "移动到目标点，不点击。",
                                new[]
                                {
                                    "仅用于人工预览落点或悬停确认位置。",
                                    "不会触发打开、选择或按钮点击。"
                                },
                                new[]
                                {
                                    "预览桌面图标位置",
                                    "预览任务栏按钮位置"
                                }),
                            BuildMouseOperation(
                                "move_click",
                                "移动到目标点后单击。",
                                new[]
                                {
                                    "适用于按钮、标签页、开始菜单项、任务栏按钮、网页链接等单击即可触发的目标。",
                                    "若 goal 是打开桌面图标或文件资源项，通常不应优先选择此操作。"
                                },
                                new[]
                                {
                                    "点击开始按钮",
                                    "点击任务栏资源管理器按钮",
                                    "点击保存按钮"
                                }),
                            BuildMouseOperation(
                                "move_double_click",
                                "移动到目标点后双击。",
                                new[]
                                {
                                    "适用于打开桌面图标、文件夹、文件资源项、此电脑等资源对象。",
                                    "当 goal 明确是“打开”且目标看起来像桌面图标或资源管理器列表项时，应优先考虑此操作。"
                                },
                                new[]
                                {
                                    "打开此电脑",
                                    "打开桌面上的文件夹",
                                    "打开资源管理器中的文件"
                                }),
                            BuildMouseOperation(
                                "move_right_click",
                                "移动到目标点后右击。",
                                new[]
                                {
                                    "适用于需要弹出右键菜单、上下文菜单或更多操作菜单的场景。"
                                },
                                new[]
                                {
                                    "打开桌面图标右键菜单",
                                    "查看文件的更多操作"
                                })
                        }
                    }
                }
            };
        }

        public static string BuildCatalogJson()
        {
            return BuildCatalog().ToString(Formatting.None);
        }

        public static JObject BuildCompactCatalog()
        {
            return new JObject
            {
                ["version"] = "ui.command.catalog.v2.compact",
                ["source"] = "code",
                ["selectionRules"] = new JArray
                {
                    "goal 表示打开桌面图标、文件夹、文件资源项或“此电脑”等资源对象时，优先使用 mouse.move_double_click。",
                    "goal 指向按钮、任务栏按钮、开始菜单项、菜单项或链接时，优先使用 mouse.move_click。",
                    "goal 指向右键菜单、上下文菜单或更多操作时，优先使用 mouse.move_right_click。",
                    "当前只是人工预览落点、悬停确认位置时，使用 mouse.move。"
                },
                ["commandTypes"] = new JArray
                {
                    new JObject
                    {
                        ["name"] = "mouse",
                        ["enabled"] = true,
                        ["operationSelectionHint"] = "打开资源对象偏双击；按钮、菜单和任务栏入口偏单击；右键菜单偏右击；纯预览偏移动。",
                        ["operations"] = new JArray
                        {
                            BuildCompactMouseOperation(
                                "move",
                                "仅用于预览落点，不触发任何动作。"),
                            BuildCompactMouseOperation(
                                "move_click",
                                "适用于按钮、任务栏按钮、开始菜单项、菜单项等单击即可触发的目标。"),
                            BuildCompactMouseOperation(
                                "move_double_click",
                                "适用于桌面图标、文件夹、文件资源项、此电脑等需要打开资源对象的目标。"),
                            BuildCompactMouseOperation(
                                "move_right_click",
                                "适用于需要弹出右键菜单或上下文菜单的目标。")
                        }
                    }
                }
            };
        }

        public static string BuildCompactCatalogJson()
        {
            return BuildCompactCatalog().ToString(Formatting.None);
        }

        private static JObject BuildMouseOperation(
            string name,
            string description,
            IEnumerable<string> usageHints,
            IEnumerable<string> examples)
        {
            return new JObject
            {
                ["name"] = name,
                ["enabled"] = true,
                ["description"] = description,
                ["usageHints"] = new JArray((usageHints ?? Array.Empty<string>()).Select(x => x)),
                ["examples"] = new JArray((examples ?? Array.Empty<string>()).Select(x => x)),
                ["requiredArgs"] = new JArray("point_2d"),
                ["optionalArgs"] = new JArray(
                    "lane",
                    "captureLeft",
                    "captureTop",
                    "captureWidth",
                    "captureHeight")
            };
        }

        private static JObject BuildCompactMouseOperation(string name, string usageHint)
        {
            return new JObject
            {
                ["name"] = name,
                ["enabled"] = true,
                ["usageHints"] = new JArray(usageHint),
                ["requiredArgs"] = new JArray("point_2d"),
                ["optionalArgs"] = new JArray(
                    "lane",
                    "captureLeft",
                    "captureTop",
                    "captureWidth",
                    "captureHeight")
            };
        }
    }
}
