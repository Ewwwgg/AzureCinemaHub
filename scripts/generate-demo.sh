#!/usr/bin/env bash
set -euo pipefail
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
out="${1:-$repo/demos}"
mkdir -p "$out"
render() {
  local file="$1" color="$2" stripe="$3" label="$4"
  ffmpeg -hide_banner -loglevel error -y -f lavfi -i "color=c=$color:s=640x360:r=24:d=8" \
    -vf "drawgrid=w=40:h=40:t=1:c=white@0.12,drawbox=x=44:y=38:w=552:h=284:c=$stripe@0.32:t=2,drawtext=font='DejaVu Sans':text='AZURE CINEMA HUB':x=48:y=64:fontsize=16:fontcolor=white,drawtext=font='DejaVu Sans':text='$label':x=(w-text_w)/2:y=145:fontsize=48:fontcolor=white,drawtext=font='DejaVu Sans':text='IT STEP  /  ORIGINAL DEMO':x=48:y=280:fontsize=15:fontcolor=white,drawtext=font='DejaVu Sans':text='00%{pts\\:hms}':x=470:y=281:fontsize=16:fontcolor=white,fade=t=in:st=0:d=0.5,fade=t=out:st=7.5:d=0.5" \
    -pix_fmt yuv420p -c:v libx264 -profile:v baseline -level 3.0 -movflags +faststart -crf 20 -an "$out/$file"
}
render orbit.mp4 0x19234d 0x9facf8 "ORBIT  /  01"
render lighthouse.mp4 0x114337 0x99f3ce "LIGHTHOUSE  /  02"
render signal.mp4 0x4b1f3d 0xf5aee3 "SIGNAL  /  03"
