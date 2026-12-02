# syntax=docker/dockerfile:1
# check=skip=InvalidDefaultArgInFrom
ARG UPSTREAM_IMAGE=ghcr.io/hotio/base
ARG UPSTREAM_TAG_SHA=alpinevpn-fc6b883

# Everything runs on the build platform; nothing executes in the target arch, so arm64 builds need no emulation.
# Keep the alpine tag in line with /etc/alpine-release of the base image above.
FROM --platform=$BUILDPLATFORM alpine:3.23.8 AS build
ARG TARGETARCH
ARG VERSION
ARG VERSION_BRANCH
# Must match APP_DIR of the base image
ARG APP_DIR=/app

COPY Kawarr.${VERSION_BRANCH}.${VERSION}.linux-musl-*.tar.gz /tmp/

RUN case "${TARGETARCH}" in \
      amd64) RUNTIME=x64; APK_ARCH=x86_64 ;; \
      arm64) RUNTIME=arm64; APK_ARCH=aarch64 ;; \
      *) echo "unsupported TARGETARCH=${TARGETARCH}" >&2; exit 1 ;; \
    esac && \
    mkdir -p "/out${APP_DIR}/bin" && \
    tar xzf "/tmp/Kawarr.${VERSION_BRANCH}.${VERSION}.linux-musl-${RUNTIME}.tar.gz" -C "/out${APP_DIR}/bin" --strip-components=1 --no-same-owner && \
    rm -rf "/out${APP_DIR}/bin/Kawarr.Update" && \
    printf 'PackageVersion=%s\nPackageAuthor=[Kawarr](https://git.sapphic.world/Kawarr/Kawarr)\nUpdateMethod=Docker\nBranch=%s\n' "${VERSION}" "${VERSION_BRANCH}" > "/out${APP_DIR}/package_info" && \
    chmod -R u=rwX,go=rX "/out${APP_DIR}" && \
    chmod +x "/out${APP_DIR}/bin/Kawarr" "/out${APP_DIR}/bin/ffprobe" && \
    # Foreign-arch libs are only unpacked (--no-scripts); the apk db and musl (already in the base) are dropped.
    apk add --root /tmp/libs --arch "${APK_ARCH}" --initdb --no-scripts --no-cache \
      --keys-dir "/usr/share/apk/keys/${APK_ARCH}" \
      -X https://dl-cdn.alpinelinux.org/alpine/v3.23/main \
      libintl sqlite-libs icu-libs && \
    rm -rf /tmp/libs/lib/apk /tmp/libs/etc /tmp/libs/var /tmp/libs/lib/ld-musl-* /tmp/libs/lib/libc.musl-* && \
    cp -a /tmp/libs/. /out/

COPY root/ /out/
RUN find /out/etc/s6-overlay/s6-rc.d -name "run*" -exec chmod +x {} +

FROM ${UPSTREAM_IMAGE}:${UPSTREAM_TAG_SHA}
EXPOSE 9797
ARG IMAGE_STATS
ENV IMAGE_STATS=${IMAGE_STATS} WEBUI_PORTS="9797/tcp"

COPY --from=build /out/ /
