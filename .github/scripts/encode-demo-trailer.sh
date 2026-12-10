#!/usr/bin/env bash
set -euo pipefail

fps=${1:?Usage: encode-demo-trailer.sh FPS WxH [audio_path] [tagline]}
resolution=${2:?Missing resolution}
audio_path=${3:-}
tagline=${4:-Xây dựng đô thị Việt Nam của riêng bạn}
duration=28
case "$fps" in 24|30) ;; *) echo "Unsupported trailer FPS: $fps" >&2; exit 1 ;; esac
case "$resolution" in 1280x720|1920x1080) ;; *) echo "Unsupported resolution: $resolution" >&2; exit 1 ;; esac
width=${resolution%x*}
height=${resolution#*x}
expected=$((duration * fps))
count=$(find trailer/frames -maxdepth 1 -type f -name 'frame_*.jpg' -printf '.' | wc -c)
if [[ "$count" -ne "$expected" ]]; then
  echo "Expected $expected JPEG frames at ${fps} fps, found $count." >&2
  exit 1
fi
for ((frame=1; frame<=expected; frame++)); do
  printf -v file 'trailer/frames/frame_%05d.jpg' "$frame"
  if [[ ! -s "$file" ]]; then
    echo "Missing or empty frame: $file" >&2
    exit 1
  fi
done

audio=()
audio_output=(-an)
if [[ -n "$audio_path" ]]; then
  if [[ "$audio_path" = /* ]] || ! audio_absolute=$(realpath -e -- "$audio_path") ||
      [[ "$audio_absolute" != "$PWD/"* || ! -f "$audio_absolute" ]]; then
    echo "audio_path must name a file in the repository: $audio_path" >&2
    exit 1
  fi
  case "${audio_absolute,,}" in
    *.mp3|*.wav) ;;
    *) echo "audio_path must be an MP3 or WAV file: $audio_path" >&2; exit 1 ;;
  esac
  if ! ffprobe -v error -select_streams a:0 -show_entries stream=codec_type -of csv=p=0 -- "$audio_absolute" | grep -qx audio; then
    echo "No readable audio stream in audio_path: $audio_path" >&2
    exit 1
  fi
  audio=(-stream_loop -1 -i "$audio_absolute")
  audio_output=(-map 1:a:0 -af 'afade=t=in:st=0:d=0.6,afade=t=out:st=27.3:d=0.7' -c:a aac -b:a 192k)
fi

# The checkout already contains the same OFL font as the game.
font=Assets/Resources/UI/Fonts/BeVietnamPro-Bold.ttf
if ! fc-scan --format '%{family}' "$font" | grep -q 'Be Vietnam Pro'; then
  curl --fail --silent --show-error --location --max-time 20 \
    https://raw.githubusercontent.com/google/fonts/main/ofl/bevietnampro/BeVietnamPro-Bold.ttf \
    --output trailer/downloaded-font.ttf || true
  font=trailer/downloaded-font.ttf
  if ! fc-scan --format '%{family}' "$font" | grep -q 'Be Vietnam Pro'; then
    echo 'Be Vietnam Pro is unavailable. Using Noto Sans Bold.'
    font=$(fc-match -f '%{file}' 'Noto Sans:style=Bold')
  fi
fi
cp -- "$font" trailer/title-font.ttf
printf '%s\n' "$tagline" > trailer/tagline.txt
font_settings="fontfile=trailer/title-font.ttf:fontcolor=white:expansion=none:enable='gte(t,26)'"
filters="scale=in_range=auto:out_range=tv,format=yuv420p,drawbox=x=0:y=0:w=iw:h=ih:color=black@0.29:t=fill:enable='gte(t,26)'"
filters+=",drawtext=${font_settings}:text=XCity:fontsize=h/7:x=(w-tw)/2:y=h*0.39-th/2"
filters+=",drawtext=${font_settings}:textfile=trailer/tagline.txt:fontsize=h/25:x=(w-tw)/2:y=h*0.57"
filters+=",fade=t=in:st=0:d=0.4,fade=t=out:st=27.3:d=0.7"

movie=trailer/XCity-demo-trailer.mp4
ffmpeg -hide_banner -loglevel error -y -framerate "$fps" -i trailer/frames/frame_%05d.jpg "${audio[@]}" \
  -map 0:v:0 "${audio_output[@]}" -vf "$filters" -t "$duration" -c:v libx264 -pix_fmt yuv420p \
  -crf 19 -preset medium -color_range tv -movflags +faststart "$movie"

# Scene midpoints in half seconds, which yield integral frame numbers at 24 and 30 FPS.
selection=()
for half_seconds in 5 15 26 37 47 54; do
  selection+=("eq(n\\,$((half_seconds * fps / 2)))")
done
select_filter=$(IFS=+; echo "${selection[*]}")
ffmpeg -hide_banner -loglevel error -y -i "$movie" \
  -vf "select=$select_filter,scale=480:-2,tile=3x2" -frames:v 1 -update 1 -q:v 2 trailer/trailer-storyboard.jpg

ffprobe -v error -show_format -show_streams -of json "$movie" > trailer/video-probe.json
python3 - "$width" "$height" "$fps" "$expected" <<'PYTHON'
import json
import sys
from fractions import Fraction

width, height, fps, count = map(int, sys.argv[1:])
with open("trailer/video-probe.json", encoding="utf-8") as file:
    probe = json.load(file)
video = next(stream for stream in probe["streams"] if stream["codec_type"] == "video")
actual = (video["codec_name"], video["pix_fmt"], video["width"], video["height"],
          Fraction(video["avg_frame_rate"]), int(video["nb_frames"]))
expected = ("h264", "yuv420p", width, height, fps, count)
if actual != expected:
    sys.exit(f"Trailer video mismatch: {actual!r}, expected {expected!r}.")
seconds = float(probe["format"]["duration"])
if abs(seconds - 28.0) > 0.1:
    sys.exit(f"Trailer duration {seconds:.3f}s does not match 28 seconds.")
print(f"Trailer verified: {width}x{height} at {fps} fps, {count} frames, {seconds:.3f}s, H.264 yuv420p.")
PYTHON

rm -r -- trailer/frames
