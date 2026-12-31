#!/bin/sh
# SPDX-License-Identifier: GPL-3.0-only
# 在 NAS 上从离线包启动。源码目录可先在仓库根目录 docker build。
set -eu
cd "$(dirname "$0")"
umask 077
image=mihomehub:0.3.0
command -v docker >/dev/null || { echo "请先安装并启动 Docker。" >&2; exit 1; }
docker compose version >/dev/null || { echo "需要 Docker Compose v2 或更高版本。" >&2; exit 1; }
platform=$(docker version --format '{{.Server.Os}}-{{.Server.Arch}}')
case "$platform" in
  linux-amd64|linux-arm64) ;;
  *) echo "仅支持 Linux AMD64 或 ARM64。检测到 $platform" >&2; exit 1 ;;
esac
archive="mihomehub-0.3.0-$platform.tar"
if [ -f "$archive" ]; then
  if [ -f SHA256SUMS ]; then
    if command -v sha256sum >/dev/null; then sha256sum -c SHA256SUMS
    else echo "此系统没有 sha256sum，请先手动校验离线包。" >&2; exit 1; fi
  fi
  docker load -i "$archive"
elif [ -f SHA256SUMS ]; then
  echo "此压缩包不适用于 $platform 或未解压完整，请核对架构。" >&2; exit 1
elif ! docker image inspect "$image" >/dev/null 2>&1; then
  echo "需要 $archive，或先在仓库根目录运行 docker build -t $image -f Hub/Dockerfile ." >&2; exit 1
fi
actual=$(docker image inspect "$image" --format '{{.Os}}-{{.Architecture}}')
[ "$actual" = "$platform" ] || { echo "镜像架构和主机不符。" >&2; exit 1; }
if [ ! -f .env ]; then
  key=$(docker run --rm --network none --pull never "$image" --generate-key)
  case "$key" in
    *[!a-f0-9]*|'') echo "无法创建访问密钥。" >&2; exit 1 ;;
  esac
  [ "${#key}" = 64 ] || exit 1
  (set -C; printf 'HUB_ACCESS_KEY=%s\nTZ=Asia/Shanghai\nHUB_PORT=8787\nHUB_WEB_PORT=8788\n' "$key" > .env)
  unset key
  echo "已将访问密钥保存到当前目录的 .env 文件。请勿公开该文件。"
fi
# 命令行重复执行仍复用同一个项目、数据卷和访问密钥。
docker compose -p mihomehub --env-file .env -f compose.yaml config -q
docker compose -p mihomehub --env-file .env -f compose.yaml up -d --pull never --no-build --wait --wait-timeout 120
echo "用浏览器打开下方的 NAS 局域网地址。首次访问请先核对证书 SHA-256 指纹，再输入 .env 的访问密钥。"
docker compose -p mihomehub --env-file .env -f compose.yaml logs --tail 60 mihomehub | grep -E 'Web TLS SHA-256|MiHomeHub Web https://' || true
