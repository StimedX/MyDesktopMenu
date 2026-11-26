# 发布流程：开发工作区(Usual\DesktopOrganizer) -> GitHub 镜像仓库(git\MyDesktopMenu) -> commit -> push
# 用法: powershell -NoProfile -ExecutionPolicy Bypass -File publish-to-git.ps1 [-Message "commit message"]
param([string]$Message = "sync: publish from workspace")
$ErrorActionPreference = 'Stop'
$src = 'D:\AIWorkSpace\QoderCn\Usual\DesktopOrganizer'
$dst = 'D:\AIWorkSpace\git\MyDesktopMenu'
robocopy $src $dst /E /XD .git bin obj dist _scratch /XF *.exe *.pdb /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy failed $LASTEXITCODE" }
Push-Location $dst
git add -A
$dirty = git status --porcelain
if ($dirty) {
    git -c user.name="std" -c user.email="std@local" commit -m $Message | Out-Null
    git push origin main
    "published: $Message"
} else {
    "nothing to publish"
}
Pop-Location