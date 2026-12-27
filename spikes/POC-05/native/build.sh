#!/bin/sh
# POC-05 native build. Runs inside the poc05-native Docker image with the
# spike directory mounted at /work. Usage: build.sh <target>
#   linux-x64 | win-x64 | android-arm64
# Outputs: native/out/<target>/sqlcipher.{so,dll}
#
# Cross builds keep the BUILD compiler (for jimsh0/lemon/mksourceid codegen
# tools) as the container's native gcc and pass the TARGET compiler explicitly
# to configure. OpenSSL's Configure is happier with gcc-style names, so a shim
# directory is only used around the OpenSSL build for win-x64.
set -eu
cd "$(dirname "$0")"
ROOT=$(pwd)
. ./versions.env

TARGET="${1:-}"
case "$TARGET" in
  linux-x64|win-x64|android-arm64) ;;
  *) echo "usage: $0 <linux-x64|win-x64|android-arm64>" >&2; exit 2 ;;
esac

DEPS=.deps
BLD=.build/$TARGET
OUT=out/$TARGET
mkdir -p "$DEPS" "$BLD" "$OUT"

fetch() {
  url="$1"; file="$2"; sha="$3"
  if [ ! -f "$file" ]; then
    echo ">> fetching $url"
    curl -fsSL -o "$file" "$url"
  fi
  echo "$sha  $file" | sha256sum -c -
}

fetch "$SQLCIPHER_URL" "$DEPS/sqlcipher-$SQLCIPHER_VERSION.tar.gz" "$SQLCIPHER_SHA256"
fetch "$OPENSSL_URL"   "$DEPS/openssl-$OPENSSL_VERSION.tar.gz"   "$OPENSSL_SHA256"
[ -d "$DEPS/$SQLCIPHER_DIR" ] || tar xzf "$DEPS/sqlcipher-$SQLCIPHER_VERSION.tar.gz" -C "$DEPS"
[ -d "$DEPS/$OPENSSL_DIR" ]   || tar xzf "$DEPS/openssl-$OPENSSL_VERSION.tar.gz"   -C "$DEPS"

# --- per-target toolchain -------------------------------------------------
HOST_ARG=""
TARGET_CC=gcc
TARGET_CXX=g++
TARGET_AR=ar
TARGET_RANLIB=ranlib
case "$TARGET" in
  linux-x64)
    OPENSSL_CFG=linux-x86_64
    ;;
  win-x64)
    OPENSSL_CFG=mingw64
    HOST_ARG="--host=x86_64-w64-mingw32"
    TARGET_CC=x86_64-w64-mingw32-gcc
    TARGET_CXX=x86_64-w64-mingw32-g++
    TARGET_AR=x86_64-w64-mingw32-ar
    TARGET_RANLIB=x86_64-w64-mingw32-ranlib
    ;;
  android-arm64)
    OPENSSL_CFG=android-arm64
    HOST_ARG="--host=aarch64-linux-android"
    NDKBIN="$ANDROID_NDK_HOME/toolchains/llvm/prebuilt/linux-x86_64/bin"
    TARGET_CC="$NDKBIN/aarch64-linux-android21-clang"
    TARGET_CXX="$NDKBIN/aarch64-linux-android21-clang++"
    TARGET_AR="$NDKBIN/llvm-ar"
    TARGET_RANLIB="$NDKBIN/llvm-ranlib"
    ;;
esac

# --- OpenSSL (static) ------------------------------------------------------
OCD=$BLD/openssl
OIB=$BLD/openssl-install
mkdir -p "$OCD" "$OIB/lib" "$OIB/include"
if [ ! -f "$OIB/lib/libcrypto.a" ]; then
  echo ">> building OpenSSL $OPENSSL_VERSION for $TARGET"
  SHIM=$BLD/openssl-shim
  mkdir -p "$SHIM"
  case "$TARGET" in
    win-x64)
      # OpenSSL 'mingw64' expects gcc-style names.
      P=x86_64-w64-mingw32
      ln -sf "$(command -v $P-gcc)"    "$SHIM/gcc"
      ln -sf "$(command -v $P-g++)"    "$SHIM/g++"
      ln -sf "$(command -v $P-ar)"     "$SHIM/ar"
      ln -sf "$(command -v $P-ranlib)" "$SHIM/ranlib"
      export PATH="$ROOT/$SHIM:$PATH"
      ;;
    android-arm64)
      # OpenSSL's android-* config requires ANDROID_NDK_ROOT and wants the
      # NDK's own clang/llvm-ar first on PATH (it verifies they live under
      # $ANDROID_NDK_ROOT, so shims outside the NDK are rejected). It then
      # selects <triarch>-linux-android<api>-clang itself.
      export ANDROID_NDK_ROOT="$ANDROID_NDK_HOME" ANDROID_API=21
      export PATH="$NDKBIN:$PATH"
      ;;
  esac
  ( cd "$OCD" && "$ROOT/$DEPS/$OPENSSL_DIR/Configure" "$OPENSSL_CFG" no-shared no-tests \
      --prefix="$ROOT/$OIB" --openssldir="$ROOT/$OIB" )
  ( cd "$OCD" && make -j"$(nproc)" build_libs )
  cp "$OCD/libcrypto.a" "$OIB/lib/"
  cp -r "$DEPS/$OPENSSL_DIR/include/openssl" "$OIB/include/"
  cp -r "$OCD/include/openssl"        "$OIB/include/" 2>/dev/null || true
fi

# --- SQLCipher -------------------------------------------------------------
# Flags per README: SQLITE_HAS_CODEC, EXTRA_INIT(+_MUTEXED recommended),
# EXTRA_SHUTDOWN, tempstore, FTS5, link OpenSSL libcrypto.
SCD=$BLD/sqlcipher-bld
mkdir -p "$SCD"
EXTRA_CFLAGS="-O2 -I$ROOT/$OIB/include -DSQLITE_HAS_CODEC -DSQLITE_TEMP_STORE=2 \
  -DSQLITE_EXTRA_INIT=sqlcipher_extra_init \
  -DSQLITE_EXTRA_INIT_MUTEXED=sqlcipher_extra_init \
  -DSQLITE_EXTRA_SHUTDOWN=sqlcipher_extra_shutdown"
case "$TARGET" in
  linux-x64)
    EXTRA_LDFLAGS="-L$ROOT/$OIB/lib -lcrypto -ldl -lpthread"
    ;;
  win-x64)
    EXTRA_LDFLAGS="-L$ROOT/$OIB/lib -lcrypto -lws2_32 -lbcrypt -lcrypt32 -Wl,-Bstatic -lwinpthread -Wl,-Bdynamic"
    EXTRA_CFLAGS="$EXTRA_CFLAGS -static-libgcc"
    ;;
  android-arm64)
    # Bionic libc includes pthread/dl; there is no libpthread.so to link.
    EXTRA_LDFLAGS="-L$ROOT/$OIB/lib -lcrypto -ldl -llog"
    ;;
esac

echo ">> configuring SQLCipher $SQLCIPHER_VERSION for $TARGET"
# Toolchain goes in the environment: autosetup probes $CC/$AR/$RANLIB (and
# $host-prefixed variants under --host) before it honours trailing VAR=value
# arguments, so passing them as arguments alone can leave the probe on cc/gcc.
( cd "$SCD" && \
  CC="$TARGET_CC" CXX="${TARGET_CXX:-$TARGET_CC}" AR="$TARGET_AR" RANLIB="$TARGET_RANLIB" \
  "$ROOT/$DEPS/$SQLCIPHER_DIR/configure" $HOST_ARG \
    --with-tempstore=yes --enable-fts5 \
    CFLAGS="$EXTRA_CFLAGS" LDFLAGS="$EXTRA_LDFLAGS" )

echo ">> building SQLCipher $TARGET"
( cd "$SCD" && make -j"$(nproc)" so )

# Collect the shared library.
case "$TARGET" in
  linux-x64)
    so=$(find "$SCD" -name "libsqlite3.so*" | head -1)
    cp "$so" "$OUT/sqlcipher.so"
    ;;
  win-x64)
    dll=$(find "$SCD" -name "*.dll" | head -1)
    cp "$dll" "$OUT/sqlcipher.dll"
    ;;
  android-arm64)
    so=$(find "$SCD" -name "libsqlite3.so" | head -1)
    cp "$so" "$OUT/libsqlcipher.so"
    ;;
esac
ls -la "$OUT"
echo ">> done: $OUT"
