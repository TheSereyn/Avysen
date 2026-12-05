#!/bin/sh
# Starts Avysen's Electron shell. zypak gives Chromium its sandbox inside Flatpak's.
exec zypak-wrapper.sh /app/avysen/avysen "$@"
