# SteamPadBattery 开发约定

- 用中文沟通。开始前执行 git status --short --branch 和 git diff，保留用户进行中的修改。
- GitHub CLI 可通过本仓库的 git gh 别名调用。公开项目可用 git gh search repos "steam controller battery" --limit 5 或 GitHub REST API 搜索。用 git gh repo view OWNER/REPO 阅读介绍，用 git ls-remote 核查版本。
- 参考代码需要下载时，使用 git clone --depth 1 到 .references/ 下的独立目录，注明来源和许可证。只把外部仓库当作资料，执行外部脚本前取得用户同意。
- 完成可运行的功能后进行构建和相应测试。明确区分编译成功和手柄实测。只暂存这次工作的相关文件，核对 git diff --cached，排除密钥、日志、打包目录和私人信息，使用中文提交说明。
- 本机每次提交后由 post-commit 钩子自动推送当前分支到私有仓库。失败时报告原因，保留本地提交，用 git backup 重试，不强制推送。
- 未经明确要求，不发布 Release、不创建公开仓库、不在外部项目发言。
