# Kawarr runtime image, built from source. Usage:
#   docker run -p 9797:9797 -v kawarr-config:/config -v /path/to/anime:/anime <image>
# Multi-arch: docker buildx build --platform linux/amd64,linux/arm64 .
# The build stages run on the build host and cross-publish for the target, so no emulation is needed.

FROM --platform=$BUILDPLATFORM node:24-bookworm-slim AS ui
WORKDIR /src
COPY package.json yarn.lock .yarnrc* ./
RUN corepack enable && yarn install --frozen-lockfile --network-timeout 600000
# vite also reads src/NzbDrone.Core/Localization, so the UI stage needs the whole tree
COPY . .
RUN yarn build

# Keep in sync with global.json. Runs once on the build host and publishes both architectures,
# so a multi-platform build compiles a single time; the final stage copies its own architecture's output.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.404-noble AS backend
ARG KAWARR_VERSION=
ARG KAWARR_BRANCH=main
WORKDIR /src
COPY . .
RUN set -eu; \
    if [ -n "$KAWARR_VERSION" ]; then \
      sed -i -e "s/<AssemblyVersion>[0-9.*]\+<\/AssemblyVersion>/<AssemblyVersion>$KAWARR_VERSION<\/AssemblyVersion>/" \
             -e "s/<AssemblyConfiguration>[\$()A-Za-z-]\+<\/AssemblyConfiguration>/<AssemblyConfiguration>$KAWARR_BRANCH<\/AssemblyConfiguration>/" src/Directory.Build.props; \
    fi; \
    mkdir -p /out/config; \
    for pair in amd64:linux-x64 arm64:linux-arm64; do \
      arch=${pair%%:*}; rid=${pair#*:}; \
      dotnet msbuild -restore src/Kawarr.sln -p:SelfContained=true -p:Configuration=Release -p:Platform=Posix -p:RuntimeIdentifiers=$rid -t:PublishAllRids; \
      cp -r _output/net10.0/$rid/publish /out/$arch; \
      rm -f /out/$arch/ServiceInstall.* /out/$arch/ServiceUninstall.* /out/$arch/Kawarr.Windows.*; \
    done
COPY --from=ui /src/_output/UI /out/amd64/UI
COPY --from=ui /src/_output/UI /out/arm64/UI

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble
ARG TARGETARCH
COPY --from=backend --chown=app:app /out/${TARGETARCH} /app/Kawarr
COPY --from=backend --chown=app:app /out/config /config
USER app
VOLUME /config
EXPOSE 9797
ENTRYPOINT ["/app/Kawarr/Kawarr", "-nobrowser", "-data=/config"]
