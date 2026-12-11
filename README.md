# MaaEnd 桌面分身

把 MaaEnd 放进 Windows 原生子会话（Child Session）运行，主桌面留给你继续使用。宿主可以隐藏到托盘；它不会下载、安装或修改 MaaEnd。

**[下载最新版](https://github.com/qihang518887/maaend-child-session/releases/latest)** · 已配置好分身环境，只需下载 `MaaEnd-ChildSession.exe`；首次配置或需要排障，请选 Windows ZIP。

## 灵感与致谢

- **桌面分身来自哪里？** 感谢 [BetterGI（更好的原神）](https://github.com/babalae/better-genshin-impact) 的作者和贡献者。把 Windows Child Session 用作自动化程序的独立桌面，这个想法来自 BGI 的[桌面分身实现](https://github.com/babalae/better-genshin-impact/tree/main/BetterGenshinImpact/Service/ChildSession)。本项目将这个思路用于 MaaEnd。
- **为什么找程序不用遍历文件夹？** 感谢 Lemxy 和 [WinRust](https://github.com/Lemxy/WinRust) 的贡献者。这里的 NTFS 搜索参考了 [rust-search 的卷枚举实现](https://github.com/Lemxy/WinRust/blob/c46def6e53f3c747c3c514b2b401f93291d2b04e/plugins/rust-search/src/main.rs#L195-L259)：用 `FSCTL_ENUM_USN_DATA` 分批读取文件记录。宿主用 C# 实现精确文件名匹配，只为命中项解析路径，不安装 WinRust，也不创建常驻索引。WinRust 的 MIT 许可声明附在文末。

## 双击使用，不用输入命令

1. **日常启动：** 先安装或解压 MaaEnd，再双击 `maaend后台.exe`，确认找到的 MaaEnd 路径即可。也可以把目标程序或快捷方式拖到后台 EXE 上跳过搜索。电脑已经配置好时，**单独一个后台 EXE 就能运行**，不需要维护工具或 BCU。
2. **首次配置或排障：** 从 [GitHub Releases](https://github.com/qihang518887/maaend-child-session/releases) 下载对应版本的 Windows ZIP，完整解压后双击 `MaaEnd-Tools.exe`，按菜单选择。环境检测只读，不会开启远程桌面。
   - 第 1 项先查本机 RDP-Tcp 是否正在监听。显示 `OK (Listen)` 就不按家庭版、专业版或厂商定制版作判断；第 5 项仍单独检查分身需要的 Child Session API。
   - 未监听时，先看服务状态和有效策略（第 3、4 项）；若服务或监听策略未开启，可在维护工具菜单选择 2 后复查。家庭版标识只是组件可能缺失的线索，不是升级系统的依据。若权限不足而无法确认监听，请以管理员权限重新检测。若组策略禁止远程桌面，请联系策略管理员：本地修复会在更改服务前停止，也不会写入机器级密码提示策略。
   - 若当前 Windows 账户有登录密码，在维护工具菜单选择 3 保存本机凭据。
3. **隐藏和恢复：** 点击“隐藏至托盘”后，在主桌面任务栏右下角（含 `^` 隐藏图标）双击蓝底白色 **M**。找不到图标就再次双击后台 EXE，只恢复已有窗口，不会重复启动。隐藏不会最小化或注销分身；要结束分身，请用“注销分身”。

维护工具的“一键免密”选项只负责保存密码，可以取消而不改动原凭据。需要更换已保存的密码时，再在维护工具菜单选择 3。新保存的凭据使用当前账户的 Windows DPAPI 加密，位置是 `%LOCALAPPDATA%\MaaEndChildSession\session_cred.dat`。读取或解密失败时会提示重新保存；不要分享任何凭据文件。分辨率为 1600×900，宿主按原像素显示，不做缩放。

## 启动时如何选择 MaaEnd？

| 优先级 | 你怎么启动 | 宿主怎么处理 |
| --- | --- | --- |
| 1 | 拖入 EXE 或快捷方式 | 只使用指定目标，跳过搜索。快捷方式保留参数和工作目录；目标失效时停止，不改开其他副本。 |
| 2 | 直接双击，宿主旁有 `MaaEnd.exe` | 显示同目录候选，确认即可，不扫盘。 |
| 3 | 直接双击，同目录没找到 | 枚举本地固定 NTFS 卷的文件表，列出匹配路径供选择。网络盘或其他文件系统请用拖入方式。 |

自动搜索不会仅凭文件名启动程序，即使只有一个结果也要确认完整路径。关闭搜索窗口即取消；取消或未找到目标都不会新建分身。

宿主在主桌面请求 UAC 提权，只接受当前账户确认。请只拖入信任的程序或快捷方式：启动任务申请的是当前账户在分身中可用的最高权限，不保证目标进程一定取得 High 令牌。

## Windows ZIP 里有什么

以下是维护工具内置菜单后的版本布局；旧版（如 v1.0.3）不同。GitHub 自动生成的 **Source code** 是源码，不含可运行的 EXE。

| 文件 | 什么时候用 |
| --- | --- |
| `maaend后台.exe` | 日常双击启动；只需要后台时可单独使用。 |
| `MaaEnd-Tools.exe` | 双击后按菜单选择：1 环境检测、2 一键开启RDP、3 一键免密。 |
| `修复家庭版RDP.bat`、`HWID_Activation.cmd` | 可选的家庭版转换与 HWID 激活工具，仅随 Release 提供；正常启动不需要。 |
| `README.md` | 本使用说明。 |

若托盘一直看不到图标，先再次双击后台 EXE 恢复窗口。要排查原因，请双击 `MaaEnd-Tools.exe` 选择 1，查看“托盘权限”。它比较的是**本次维护工具**与任务栏 Explorer 的账户、会话和完整性，不是对已经运行的后台 EXE 的测量。

## 发布者警告或连接白屏

如果出现“无法验证发布者”并且分身一直停在“正在连接”，双击 `MaaEnd-Tools.exe` 选择 1。第 7 项只读检查与维护工具同目录的后台 EXE（`maaend后台.exe` 或独立下载版 `MaaEnd-ChildSession.exe`），不检查维护工具自身。提示未检测时，请确认后台 EXE 的文件名和位置。

本次在本机确认：目录继承的 Low 完整性标签会使文件被判为 Internet 区域；恢复桌面分身目录的 Medium 完整性后，同一个 EXE 即可建立 Child Session。完整性标签属于本机文件权限，不在 ZIP 内保存。遇到相同情况应检查解压目录的权限，或在正常本地目录重新解压；不要关闭全局安全检查。

浏览器下载的 ZIP 也可能带有 Windows 下载标记。确认下载来源后，可在 ZIP 属性中使用“解除锁定”（若显示），再解压。维护工具或脚本未签名时，发布者警告不等同于杀毒软件检出病毒。

环境检测和状态查询均为只读，不会启用 Child Session 或改动系统策略；连接认证由 Windows 原生控件处理。

<details>
<summary>第三方许可：WinRust（仅适用于所参考的上游部分）</summary>

```text
MIT License

Copyright (c) 2026 Lemxy

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

</details>
