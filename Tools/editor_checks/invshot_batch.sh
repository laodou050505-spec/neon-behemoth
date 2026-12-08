#!/bin/bash
# shot.sh "name px py pz tx ty tz fov" ... 依次截图并缩到 900
for a in "$@"; do echo "$a" > /tmp/monster_game/arg2.txt; n=${a%% *}
~/.local/bin/py3 ~/.unity/monster-tools/cs.py - < /tmp/monster_game/invshot.cs 2>&1 | grep -E "rror|Log" | head -2 | cut -c1-200
sips -Z 900 shots/inv/$n.png --out shots/inv/s_$n.png >/dev/null 2>&1; done
