# 发布流程：开发工作区(Usual\DesktopOrganizer) -> GitHub 镜像仓库(git\MyDesktopMenu) -> commit -> push
# 用法: powershell -NoProfile -ExecutionPolicy Bypass -File publish-to-git.ps1 [-Message "commit message"]
# 同步为 /MIR 镜像：工作区已删除的文件会在镜像中删除；/XD 排除的目录（含镜像 .git）不会被 purge。
# git add -A 后校验暂存区：发现 *.exe / *.pdb / _scratch 立即 reset 并中断。
param([string]$Message = "sync: publish from workspace")
$ErrorActionPreference = 'Stop'
$src = 'D:\AIWorkSpace\QoderCn\Usual\DesktopOrganizer'
$dst = 'D:\AIWorkSpace\git\MyDesktopMenu'
robocopy $src $dst /MIR /XD .git bin obj dist _scratch /XF *.exe *.pdb /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy failed $LASTEXITCODE" }
Push-Location $dst
git add -A
$staged = @(git diff --cached --name-only)
$bad = @($staged | Where-Object { $_ -match '\.(exe|pdb)$' -or $_ -match '(^|/)_scratch/' })
if ($bad.Count -gt 0) {
    git reset -q
    Pop-Location
    throw ("staged forbidden files, aborted: " + ($bad -join ', '))
}
$dirty = git status --porcelain
if ($dirty) {
    git -c user.name="std" -c user.email="std@local" commit -m $Message | Out-Null
    git push origin main
    "published: $Message"
} else {
    "nothing to publish"
}
Pop-Location