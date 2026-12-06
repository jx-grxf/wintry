#!/usr/bin/env bash
# Samples the running Wintry for a while and prints average CPU, memory
# footprint and the graphics buffers behind it.
#
#   script/measure.sh [seconds]     default 30
set -euo pipefail

SECONDS_TOTAL="${1:-30}"
PID="$(pgrep -x Wintry || true)"
[[ -n "${PID}" ]] || { echo "error: Wintry is not running" >&2; exit 1; }

SAMPLES=$(( SECONDS_TOTAL / 2 ))
(( SAMPLES >= 2 )) || SAMPLES=2

# top's first sample has no CPU history, so it is dropped.
CPU="$(top -l $(( SAMPLES + 1 )) -s 2 -pid "${PID}" -stats pid,cpu \
    | awk -v pid="${PID}" '$1 == pid { n++; if (n > 1) { sum += $2; c++ } } END { printf "%.1f", (c ? sum / c : 0) }')"

FOOTPRINT="$(footprint "${PID}" 2>/dev/null | awk '/phys_footprint:/ { print $2, $3; exit }')"
SURFACES="$(vmmap --summary "${PID}" 2>/dev/null | awk '$1 == "IOSurface" { print $3; exit }')"
# top reports idle wakeups as a running total; the rate is the difference over 4 s.
WAKEUPS="$(top -l 2 -s 4 -pid "${PID}" -stats pid,idlew \
    | awk -v pid="${PID}" '$1 == pid { gsub(/[^0-9]/, "", $2); v[++n] = $2 } END { if (n == 2) printf "%.0f", (v[2] - v[1]) / 4 }')"

echo "Wintry ${PID} over ${SECONDS_TOTAL}s"
echo "  CPU average:     ${CPU} %"
echo "  Memory:          ${FOOTPRINT}"
echo "  IOSurface:       ${SURFACES:-n/a}"
echo "  Idle wakeups/s:  ${WAKEUPS:-n/a}"
