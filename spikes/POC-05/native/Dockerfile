# POC-05 native build image. Builds SQLCipher + OpenSSL from pinned source
# for linux-x64, win-x64 (mingw-w64) and android-arm64 (NDK r27d).
FROM ubuntu:24.04

ARG DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends \
        build-essential \
        mingw-w64 \
        perl \
        make \
        curl \
        ca-certificates \
        unzip \
        xz-utils \
        pkg-config \
    && rm -rf /var/lib/apt/lists/*

# Android NDK (linux) for the android-arm64 target.
ARG NDK_ZIP_URL=https://dl.google.com/android/repository/android-ndk-r27d-linux.zip
RUN curl -fsSL -o /tmp/ndk.zip "${NDK_ZIP_URL}" \
    && mkdir -p /opt/android-ndk \
    && unzip -q /tmp/ndk.zip -d /opt/android-ndk \
    && rm /tmp/ndk.zip
ENV ANDROID_NDK_HOME=/opt/android-ndk/android-ndk-r27d

WORKDIR /work
