# syntax=docker/dockerfile:1
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src
# 对应 Dockerfile.dockerignore 的白名单，不复制桌面登录数据或本机配置。
COPY . .
RUN dotnet publish Hub/MiHomeHub.Server/MiHomeHub.Server.csproj -a "$TARGETARCH" -c Release --no-self-contained -p:UsedAvaloniaProducts= -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV HUB_DATA_DIR=/home/app/.mihomehub \
    ASPNETCORE_URLS=http://127.0.0.1:8080 \
    TZ=Asia/Shanghai
COPY --from=build /out/ ./
USER $APP_UID
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s CMD ["dotnet","MiHomeHub.Server.dll","--healthcheck"]
ENTRYPOINT ["dotnet","MiHomeHub.Server.dll"]
