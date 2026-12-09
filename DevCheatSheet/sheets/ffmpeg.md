# FFmpeg

Put `-ss` before `-i` for a fast seek; with `-c copy` cuts snap to the nearest keyframe.

## Trimming

- `ffmpeg -ss 00:01:00 -to 00:02:30 -i in.mp4 -c copy out.mp4` — Cut 1:00-2:30 without re-encoding (instant, keyframe-accurate only).
- `ffmpeg -ss 00:01:00 -i in.mp4 -t 30 -c copy out.mp4` — 30 seconds starting at 1:00, no re-encode.
- `ffmpeg -ss 00:01:00 -to 00:02:30 -i in.mp4 -c:v libx264 -crf 18 -c:a aac out.mp4` — Frame-accurate cut (re-encodes).
- `ffmpeg -f concat -safe 0 -i list.txt -c copy joined.mp4` — Join clips listed as `file 'a.mp4'` lines in list.txt (same codecs).

## Convert & compress

- `ffmpeg -i in.mov -c copy out.mp4` — Change container only (fast, if codecs fit MP4).
- `ffmpeg -i in.mkv -c:v libx264 -crf 23 -preset medium -c:a aac -b:a 128k out.mp4` — Standard H.264 MP4. CRF: lower = better/bigger, 18 ~ visually lossless, 28 small.
- `ffmpeg -i in.mp4 -c:v libx265 -crf 28 -tag:v hvc1 -c:a copy out.mp4` — H.265: about half the size; `hvc1` tag makes it play on Apple devices.
- `ffmpeg -i in.mp4 -c:v libx264 -crf 28 -preset slow -vf scale=-2:720 -c:a aac -b:a 96k small.mp4` — Shrink for sharing (720p, higher CRF).
- `ffmpeg -i in.mp4 -an -c:v copy silent.mp4` — Remove audio.
- `ffmpeg -i in.mp4 -vf "setpts=0.5*PTS" -af "atempo=2.0" fast.mp4` — Play 2x faster.
- `ffprobe -hide_banner in.mp4` — Show codecs, duration, bitrate, streams.
- `ffprobe -v error -show_entries format=duration -of csv=p=0 in.mp4` — Just the duration in seconds.

## Audio

- `ffmpeg -i in.mp4 -vn -c:a copy out.m4a` — Extract the audio track without re-encoding (AAC source).
- `ffmpeg -i in.mp4 -vn -c:a libmp3lame -q:a 2 out.mp3` — Extract as high-quality VBR MP3.
- `ffmpeg -i in.mp4 -vn -ac 1 -ar 16000 out.wav` — Mono 16 kHz WAV (speech-to-text input).
- `ffmpeg -i video.mp4 -i audio.m4a -map 0:v -map 1:a -c copy -shortest out.mp4` — Replace a video's audio.
- `ffmpeg -i in.mp3 -af loudnorm out.mp3` — Normalise loudness.

## Resize & scale

- `ffmpeg -i in.mp4 -vf scale=1280:-2 out.mp4` — Width 1280, height auto (kept even for H.264).
- `ffmpeg -i in.mp4 -vf scale=-2:1080 out.mp4` — Height 1080, width auto.
- `ffmpeg -i in.mp4 -vf "crop=640:480:100:50" out.mp4` — Crop to 640x480 starting at x=100, y=50.
- `ffmpeg -i in.mp4 -vf "transpose=1" out.mp4` — Rotate 90 degrees clockwise (2 = counter-clockwise).
- `ffmpeg -i in.mp4 -r 30 out.mp4` — Change frame rate to 30 fps.

## GIFs & frames

- `ffmpeg -ss 5 -t 4 -i in.mp4 -vf "fps=15,scale=480:-1:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse" out.gif` — Good-looking GIF (generated palette) of 4s starting at 5s.
- `ffmpeg -i in.mp4 -vf fps=1 frames/frame_%04d.png` — One frame per second as PNGs (folder must exist).
- `ffmpeg -ss 00:00:10 -i in.mp4 -frames:v 1 thumb.jpg` — Single frame at 10s.
- `ffmpeg -i in.mp4 -vf "select=eq(n\,100)" -vsync vfr frame100.png` — Exactly frame number 100.
- `ffmpeg -framerate 30 -i frames/frame_%04d.png -c:v libx264 -pix_fmt yuv420p out.mp4` — Images back into a video.

## Screen recording

- `ffmpeg -f gdigrab -framerate 30 -i desktop -c:v libx264 -preset ultrafast capture.mp4` — Record the Windows desktop (q to stop).
