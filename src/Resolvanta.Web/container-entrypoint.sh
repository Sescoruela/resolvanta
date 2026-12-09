#!/bin/sh
set -eu

if [ "$(id -u)" -eq 0 ]; then
    if [ "${Deployment__Render:-}" = "true" ] && [ "$#" -eq 0 ]; then
        install -d -m 0755 /var/lib/resolvanta
        install -d -m 0700 -o app -g app /var/lib/resolvanta/attachments /var/lib/resolvanta/keys
    fi
    exec setpriv --reuid app --regid app --init-groups --no-new-privs dotnet /app/Resolvanta.Web.dll "$@"
fi

exec dotnet /app/Resolvanta.Web.dll "$@"
