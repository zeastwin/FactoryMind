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
        public static JObject BuildMouseOnlyCatalog()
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

        public static string BuildMouseOnlyCatalogJson()
        {
            return BuildMouseOnlyCatalog().ToString(Formatting.None);
        }

        public static JObject BuildMouseOnlyCompactCatalog()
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

        public static string BuildMouseOnlyCompactCatalogJson()
        {
            return BuildMouseOnlyCompactCatalog().ToString(Formatting.None);
        }

        public static JObject BuildCatalog()
        {
            return new JObject
            {
                ["version"] = "ui.command.catalog.v3",
                ["source"] = "code",
                ["selectionRules"] = new JArray
                {
                    "当目标是按钮、菜单项、列表项、树节点、标签页、任务栏按钮或导航入口等单击即可触发的对象时，优先使用 mouse.move_click。",
                    "当目标是文件、文件夹、磁盘、桌面图标或资源管理器中的资源对象，且通常需要打开进入时，优先使用 mouse.move_double_click。",
                    "当目标是输入框、搜索框、地址栏或编辑区域，且位置已明确或可先聚焦时，优先使用 keyboard.type_text、keyboard.key_press 或 keyboard.hotkey。",
                    "当使用 keyboard.type_text、keyboard.key_press 或 keyboard.hotkey，且已知目标程序或窗口标题时，应同时传 targetWindowTitleContains，让系统先激活目标窗口，再执行输入或按键。",
                    "不要仅凭截图看起来光标在输入区，就省略 targetWindowTitleContains；尤其是启动程序后立即输入文本时，更应显式指定窗口标题。",
                    "当已知目标窗口标题，需要先把窗口拉到前台、等待其出现或等待其关闭时，优先使用 window.activate、window.wait_appear、window.wait_disappear。",
                    "当目标是打开已知路径、已知程序或已知网址，且无需先做视觉定位时，优先使用 shell.open_path、shell.launch_app、shell.open_url。",
                    "shell.open_path 的 commandLine 必须是现有文件路径、目录路径或 shell: 路径，例如 D:\\\\、D:\\\\DataAI、shell:Downloads；不要写 explorer D:、start D: 这类命令行。",
                    "shell.launch_app 的 commandLine 只填写程序名、exe 路径或可直接启动的应用标识，例如 explorer.exe、notepad.exe；不要在里面混入打开路径参数。",
                    "shell.open_url 的 commandLine 只填写 http/https 绝对网址，不要在前面拼接浏览器命令。",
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
                    },
                    new JObject
                    {
                        ["name"] = "keyboard",
                        ["enabled"] = true,
                        ["description"] = "键盘输入与快捷键命令。已知目标窗口时，优先显式传 targetWindowTitleContains，让系统先聚焦再输入。",
                        ["operationSelectionHint"] = "输入文本用 type_text；单个按键或方向键/Enter/Esc 用 key_press；组合快捷键用 hotkey。已知目标窗口时，优先同时传 targetWindowTitleContains。",
                        ["operations"] = new JArray
                        {
                            BuildOperation(
                                "type_text",
                                "向当前前台窗口或目标窗口输入文本。",
                                new[]
                                {
                                    "适用于搜索框、地址栏、输入框、表单控件等可直接输入文本的场景。",
                                    "若已知目标窗口标题，应传 targetWindowTitleContains 先聚焦目标窗口。",
                                    "不要仅凭截图推断焦点已在输入区，尤其是启动记事本、资源管理器或浏览器后立即输入时。",
                                    "当目标是“打开记事本并输入 123456”这类任务，推荐 targetWindowTitleContains=记事本。"
                                },
                                new[]
                                {
                                    "在资源管理器地址栏输入 D:\\",
                                    "在开始菜单搜索框输入 记事本",
                                    "向标题包含 记事本 的窗口输入 123456"
                                },
                                new[] { "text" },
                                new[] { "targetWindowTitleContains", "lane" }),
                            BuildOperation(
                                "key_press",
                                "按下一个或多个按键，可选配合修饰键。",
                                new[]
                                {
                                    "适用于 Enter、Esc、Tab、方向键、F1-F12 等单键动作。",
                                    "若同时给出 modifiers，会先按下修饰键，再依次按 keys。",
                                    "若已知目标窗口标题，应同时传 targetWindowTitleContains，避免按键打到错误窗口。"
                                },
                                new[]
                                {
                                    "按 Enter 确认",
                                    "按 Down 选择下一项",
                                    "向标题包含 记事本 的窗口按 Enter"
                                },
                                new[] { "keys" },
                                new[] { "modifiers", "targetWindowTitleContains", "lane" }),
                            BuildOperation(
                                "hotkey",
                                "执行组合快捷键。",
                                new[]
                                {
                                    "适用于 Ctrl+L、Alt+F4、Win+R、Ctrl+Shift+Esc 等快捷键。",
                                    "修饰键通过 modifiers 传入，动作键通过 keys 传入。",
                                    "若快捷键依赖某个已知窗口为前台，应同时传 targetWindowTitleContains。"
                                },
                                new[]
                                {
                                    "Ctrl+L 聚焦地址栏",
                                    "Win+R 打开运行",
                                    "向标题包含 资源管理器 的窗口发送 Ctrl+L"
                                },
                                new[] { "keys" },
                                new[] { "modifiers", "targetWindowTitleContains", "lane" })
                        }
                    },
                    new JObject
                    {
                        ["name"] = "window",
                        ["enabled"] = true,
                        ["description"] = "窗口级控制与等待命令。",
                        ["operationSelectionHint"] = "已知窗口标题时，激活用 activate；等待出现/消失用 wait_appear、wait_disappear；关闭窗口用 close。",
                        ["operations"] = new JArray
                        {
                            BuildOperation(
                                "activate",
                                "按窗口标题关键字激活目标窗口。",
                                new[]
                                {
                                    "适用于先把资源管理器、浏览器、程序主窗口切到前台后再执行键盘或鼠标动作。"
                                },
                                new[]
                                {
                                    "激活标题包含 资源管理器 的窗口"
                                },
                                new[] { "targetWindowTitleContains" },
                                new[] { "timeoutMs", "pollMs", "lane" }),
                            BuildOperation(
                                "wait_appear",
                                "等待指定标题关键字的窗口出现。",
                                new[]
                                {
                                    "适用于动作后等待窗口打开，再进入下一步。"
                                },
                                new[]
                                {
                                    "等待标题包含 运行 的窗口出现"
                                },
                                new[] { "targetWindowTitleContains" },
                                new[] { "timeoutMs", "pollMs", "lane" }),
                            BuildOperation(
                                "wait_disappear",
                                "等待指定标题关键字的窗口消失。",
                                new[]
                                {
                                    "适用于等待弹窗关闭或等待某个加载窗口退出。"
                                },
                                new[]
                                {
                                    "等待标题包含 正在加载 的窗口消失"
                                },
                                new[] { "targetWindowTitleContains" },
                                new[] { "timeoutMs", "pollMs", "lane" }),
                            BuildOperation(
                                "close",
                                "按窗口标题关键字关闭目标窗口。",
                                new[]
                                {
                                    "属于高风险动作，需显式传 confirmed=true。",
                                    "仅在明确要关闭当前窗口时使用。"
                                },
                                new[]
                                {
                                    "关闭标题包含 记事本 的窗口"
                                },
                                new[] { "targetWindowTitleContains" },
                                new[] { "confirmed", "timeoutMs", "pollMs", "lane" })
                        }
                    },
                    new JObject
                    {
                        ["name"] = "shell",
                        ["enabled"] = true,
                        ["description"] = "低风险 Shell 打开类命令。open_path 打开现有路径，不执行命令行；launch_app 启动程序本体；open_url 打开明确网址。",
                        ["operationSelectionHint"] = "路径本体用 open_path；程序本体用 launch_app；网址本体用 open_url。不要把 explorer D:\\\\ 这类命令行塞进 open_path 或 launch_app。",
                        ["operations"] = new JArray
                        {
                            BuildOperation(
                                "open_path",
                                "打开已知文件、目录或 shell: 路径；不是命令行执行器。",
                                new[]
                                {
                                    "适用于已知 D:\\、某目录路径或某个文件路径时直接打开。",
                                    "优先用于无需先做视觉定位的确定路径。",
                                    "commandLine 必须直接填写路径本体，例如 D:\\、D:\\DataAI、shell:Downloads。",
                                    "不要填写 explorer D:\\、start D:\\、cmd /c start D:\\。"
                                },
                                new[]
                                {
                                    "打开 D:\\",
                                    "打开 D:\\DataAI",
                                    "打开 shell:Downloads"
                                },
                                new[] { "commandLine" },
                                new[] { "workingDirectory", "lane" }),
                            BuildOperation(
                                "launch_app",
                                "启动已知程序或可执行文件。",
                                new[]
                                {
                                    "适用于启动 explorer.exe、notepad.exe 等已知程序。",
                                    "commandLine 只填写程序名、exe 路径或可直接启动的应用标识。",
                                    "不要填写 explorer D:\\、notepad.exe a.txt 这类带参数命令行。"
                                },
                                new[]
                                {
                                    "启动 notepad.exe",
                                    "启动 explorer.exe"
                                },
                                new[] { "commandLine" },
                                new[] { "workingDirectory", "lane" }),
                            BuildOperation(
                                "open_url",
                                "打开已知 http/https 网址。",
                                new[]
                                {
                                    "适用于在默认浏览器中打开明确网址。",
                                    "commandLine 只填写完整网址本体，例如 https://www.openai.com。",
                                    "不要填写 chrome https://... 或 start https://...。"
                                },
                                new[]
                                {
                                    "打开 https://www.openai.com"
                                },
                                new[] { "commandLine" },
                                new[] { "lane" })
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
                ["version"] = "ui.command.catalog.v3.compact",
                ["source"] = "code",
                ["selectionRules"] = new JArray
                {
                    "已知路径、程序或网址且无需视觉定位时优先 shell。",
                    "已知窗口标题且需要聚焦或等待时优先 window。",
                    "输入文本、确认键、方向键或快捷键时优先 keyboard。",
                    "使用 keyboard 时，如果已知目标窗口标题，优先同时传 targetWindowTitleContains，不要只凭视觉猜焦点。",
                    "shell.open_path 的 commandLine 只能是路径本体或 shell: 路径，不要写 explorer D: 或 start D:。",
                    "shell.launch_app 的 commandLine 只能是程序本体，不要带路径参数；shell.open_url 的 commandLine 只能是 http/https 绝对网址。",
                    "只有必须按当前截图点击具体控件时才使用 mouse。"
                },
                ["commandTypes"] = new JArray
                {
                    new JObject
                    {
                        ["name"] = "shell",
                        ["operationSelectionHint"] = "路径本体 open_path；程序本体 launch_app；网址本体 open_url。不要把 explorer D:\\\\ 这类命令行塞进 shell。",
                        ["operations"] = new JArray
                        {
                            BuildCompactOperation(
                                "open_path",
                                "commandLine 直接填现有路径或 shell: 路径，例如 D:\\\\、D:\\\\DataAI、shell:Downloads；不要写 explorer D:。",
                                new[] { "commandLine" },
                                new[] { "workingDirectory", "lane" }),
                            BuildCompactOperation(
                                "launch_app",
                                "commandLine 直接填程序名或 exe 路径，例如 explorer.exe、notepad.exe；不要混入参数。",
                                new[] { "commandLine" },
                                new[] { "workingDirectory", "lane" }),
                            BuildCompactOperation(
                                "open_url",
                                "commandLine 直接填 http/https 绝对网址，不要拼浏览器命令。",
                                new[] { "commandLine" },
                                new[] { "lane" })
                        }
                    },
                    new JObject
                    {
                        ["name"] = "window",
                        ["operationSelectionHint"] = "聚焦 activate；等待出现/消失 wait_appear/wait_disappear；关闭 close。",
                        ["operations"] = new JArray
                        {
                            BuildMinimalOperation("activate", new[] { "targetWindowTitleContains" }),
                            BuildMinimalOperation("wait_appear", new[] { "targetWindowTitleContains" }),
                            BuildMinimalOperation("wait_disappear", new[] { "targetWindowTitleContains" }),
                            BuildMinimalOperation("close", new[] { "targetWindowTitleContains", "confirmed" })
                        }
                    },
                    new JObject
                    {
                        ["name"] = "keyboard",
                        ["operationSelectionHint"] = "文本 type_text；快捷键 hotkey；单键 key_press。已知目标窗口时优先带 targetWindowTitleContains。",
                        ["operations"] = new JArray
                        {
                            BuildCompactOperation(
                                "type_text",
                                "text 填要输入的内容；已知目标窗口时优先同时传 targetWindowTitleContains，例如向记事本输入 123456。",
                                new[] { "text" },
                                new[] { "targetWindowTitleContains", "lane" }),
                            BuildCompactOperation(
                                "key_press",
                                "keys 填按键；若已知目标窗口，优先同时传 targetWindowTitleContains，避免按到错误窗口。",
                                new[] { "keys" },
                                new[] { "modifiers", "targetWindowTitleContains", "lane" }),
                            BuildCompactOperation(
                                "hotkey",
                                "keys+modifiers 组成快捷键；若快捷键要发给特定窗口，优先同时传 targetWindowTitleContains。",
                                new[] { "keys", "modifiers" },
                                new[] { "targetWindowTitleContains", "lane" })
                        }
                    },
                    new JObject
                    {
                        ["name"] = "mouse",
                        ["operationSelectionHint"] = "按钮菜单单击；资源对象双击；右键菜单右击；仅预览 move。",
                        ["operations"] = new JArray
                        {
                            BuildMinimalOperation("move", new[] { "point_2d" }),
                            BuildMinimalOperation("move_click", new[] { "point_2d" }),
                            BuildMinimalOperation("move_double_click", new[] { "point_2d" }),
                            BuildMinimalOperation("move_right_click", new[] { "point_2d" })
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
            return BuildOperation(
                name,
                description,
                usageHints,
                examples,
                new[] { "point_2d" },
                new[]
                {
                    "lane",
                    "captureLeft",
                    "captureTop",
                    "captureWidth",
                    "captureHeight"
                });
        }

        private static JObject BuildCompactMouseOperation(string name, string usageHint)
        {
            return BuildCompactOperation(
                name,
                usageHint,
                new[] { "point_2d" },
                new[]
                {
                    "lane",
                    "captureLeft",
                    "captureTop",
                    "captureWidth",
                    "captureHeight"
                });
        }

        private static JObject BuildOperation(
            string name,
            string description,
            IEnumerable<string> usageHints,
            IEnumerable<string> examples,
            IEnumerable<string> requiredArgs,
            IEnumerable<string> optionalArgs)
        {
            return new JObject
            {
                ["name"] = name,
                ["enabled"] = true,
                ["description"] = description,
                ["usageHints"] = new JArray((usageHints ?? Array.Empty<string>()).Select(x => x)),
                ["examples"] = new JArray((examples ?? Array.Empty<string>()).Select(x => x)),
                ["requiredArgs"] = new JArray((requiredArgs ?? Array.Empty<string>()).Select(x => x)),
                ["optionalArgs"] = new JArray((optionalArgs ?? Array.Empty<string>()).Select(x => x))
            };
        }

        private static JObject BuildCompactOperation(
            string name,
            string usageHint,
            IEnumerable<string> requiredArgs,
            IEnumerable<string> optionalArgs)
        {
            return new JObject
            {
                ["name"] = name,
                ["enabled"] = true,
                ["usageHints"] = new JArray(usageHint),
                ["requiredArgs"] = new JArray((requiredArgs ?? Array.Empty<string>()).Select(x => x)),
                ["optionalArgs"] = new JArray((optionalArgs ?? Array.Empty<string>()).Select(x => x))
            };
        }

        private static JObject BuildMinimalOperation(
            string name,
            IEnumerable<string> requiredArgs)
        {
            return new JObject
            {
                ["name"] = name,
                ["requiredArgs"] = new JArray((requiredArgs ?? Array.Empty<string>()).Select(x => x))
            };
        }
    }
}
