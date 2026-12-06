#!/usr/bin/env bash
# Watches the running Wintry for hours: memory, CPU and whether it is still
# alive. Ends early with exit 1 if the process disappears, and names the
# newest crash report if there is one.
#
#   script/soak.sh [hours] [minutes between samples]     default 10 and 5
set -euo pipefail

HOURS="${1:-10}"
EVERY_MIN="${2:-5}"
PID="$(pgrep -x Wintry || true)"
[[ -n "${PID}" ]] || { echo "error: Wintry is not running" >&2; exit 1; }

END=$(( $(date +%s) + HOURS * 3600 ))
START_MB=""
PEAK_MB=0

echo "Soak of Wintry ${PID} for ${HOURS} h, a sample every ${EVERY_MIN} min"
while (( $(date +%s) < END )); do
    if ! kill -0 "${PID}" 2>/dev/null; then
        echo "$(date '+%H:%M') Wintry ${PID} is gone"
        ls -t ~/Library/Logs/DiagnosticReports/Wintry-*.ips 2>/dev/null | head -1 | sed 's/^/crash report: /'
        exit 1
    fi
    MB="$(footprint "${PID}" 2>/dev/null | awk '/phys_footprint:/ { v = $2; if ($3 == "KB") v /= 1024; if ($3 == "GB") v *= 1024; printf "%d", v; exit }')"
    CPU="$(ps -o %cpu= -p "${PID}" | tr -d ' ')"
    [[ -n "${START_MB}" ]] || START_MB="${MB}"
    (( MB > PEAK_MB )) && PEAK_MB="${MB}"
    echo "$(date '+%H:%M') memory ${MB} MB  cpu ${CPU} %"
    sleep $(( EVERY_MIN * 60 ))
done
echo "Done: alive after ${HOURS} h, memory ${START_MB} MB at start, ${PEAK_MB} MB at peak"
