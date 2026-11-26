# 反向同步：GitHub 镜像(git\MyDesktopMenu) -> 开发工作区(Usual\DesktopOrganizer)
# 用途：工作区被改坏时，用镜像里最后已发布的好源码覆盖回工作区。
# 安全：覆盖前先把工作区整体备份到 Usual\_backup_workspace_<时间戳>（不含 bin/obj/dist/.git）；
#       /MIR 会删除工作区中镜像没有的文件（即未发布的新改动），备份可找回；
#       /XD 排除 .git/bin/obj/dist/_scratch，/XF 排除 *.exe/*.pdb，这些目录/文件不受影响。
# 用法: powershell -NoProfile -ExecutionPolicy Bypass -File restore-from-mirror.ps1 [-Force]
param([switch]$Force)
$ErrorActionPreference = 'Stop'
$src = 'D:\AIWorkSpace\git\MyDesktopMenu'
$dst = 'D:\AIWorkSpace\QoderCn\Usual\DesktopOrganizer'
if (-not $Force) {
    $ans = Read-Host "将用镜像覆盖工作区（未发布改动会被删除，已自动备份）。继续? (y/N)"
    if ($ans -ne 'y') { "aborted"; exit 0 }
}
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$backup = "D:\AIWorkSpace\QoderCn\Usual\_backup_workspace_$stamp"
robocopy $dst $backup /E /XD .git bin obj dist /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "backup robocopy failed $LASTEXITCODE" }
"backup: $backup"
robocopy $src $dst /MIR /XD .git bin obj dist _scratch /XF *.exe *.pdb /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "restore robocopy failed $LASTEXITCODE" }
"restored workspace from mirror (HEAD: " + (git -C $src log --oneline -1) + ")"