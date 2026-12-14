#!/usr/bin/env bash
set -euo pipefail

# El worker depende del cliente con la misma versión. Antes de empaquetarlo o
# publicarlo, comprueba que esa versión exacta se puede restaurar desde el feed
# con una caché de paquetes vacía, para no publicar un paquete que no se puede
# instalar.
: "${OWNER:?Falta OWNER}"
: "${ACTOR:?Falta ACTOR}"
: "${TOKEN:?Falta TOKEN}"
: "${VERSION:?Falta VERSION}"

if [[ ! "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]; then
  echo "Versión no válida: $VERSION" >&2
  exit 1
fi

FEED_URL="${FEED_URL:-https://nuget.pkg.github.com/${OWNER}/index.json}"
NUGET_ORG_URL="${NUGET_ORG_URL-https://api.nuget.org/v3/index.json}"

umask 077
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

cat > "$work/Check.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="LL.Eventos.Client" Version="[${VERSION}]" />
  </ItemGroup>
</Project>
EOF

{
  echo '<?xml version="1.0" encoding="utf-8"?>'
  echo '<configuration>'
  echo '  <packageSources>'
  echo '    <clear />'
  echo "    <add key=\"github\" value=\"${FEED_URL}\" />"
  if [[ -n "$NUGET_ORG_URL" ]]; then
    echo "    <add key=\"nuget.org\" value=\"${NUGET_ORG_URL}\" />"
  fi
  echo '  </packageSources>'
  if [[ "$FEED_URL" == https://* ]]; then
    echo '  <packageSourceCredentials>'
    echo '    <github>'
    echo "      <add key=\"Username\" value=\"${ACTOR}\" />"
    echo "      <add key=\"ClearTextPassword\" value=\"${TOKEN}\" />"
    echo '    </github>'
    echo '  </packageSourceCredentials>'
  fi
  echo '</configuration>'
} > "$work/NuGet.config"

set +e
dotnet restore "$work/Check.csproj" \
  --configfile "$work/NuGet.config" \
  --packages "$work/packages" \
  --no-cache --nologo 2>&1 | tee "$work/restore.log"
restore_code=${PIPESTATUS[0]}
set -e
if [[ "$restore_code" -ne 0 ]]; then
  if ! grep -Eq 'error NU1301:|Unable to load the service index' "$work/restore.log" \
    && grep -Eq 'NU110[123].*LL\.Eventos\.Client' "$work/restore.log"; then
    echo "LL.Eventos.Client ${VERSION} no está en el feed; publica eventos/v${VERSION} antes que worker/v${VERSION}." >&2
  else
    echo "No se pudo restaurar LL.Eventos.Client ${VERSION} desde el feed (código ${restore_code}); revisa la salida de NuGet." >&2
  fi
  exit "$restore_code"
fi
