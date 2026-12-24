# Architecture

| Project | Contents |
| --- | --- |
| `AudioBack.Core` | Platform independent: conversion, synchronization, rolling buffer, snapshots, export, settings |
| `AudioBack.Windows` | WASAPI and device enumeration through COM interop |
| `AudioBack.App` | WinUI 3 app: dashboard, settings, tray and global shortcut |
| `AudioBack.Cli` | Console tool for diagnostics |

## Data flow

1. One capture thread per source reads packets (shared mode, event driven; loopback
   for system audio), copies them into pooled arrays and posts them to a bounded
   queue. Full queues drop packets and count them.
2. One processing thread decodes each packet, places it on the shared timeline by its
   QPC timestamp, resamples it to 48 kHz and writes 16-bit PCM into the rolling buffer.

## Timeline and drift

Frame 0 is the engine start. Packet placement uses the timestamp returned by
`IAudioCaptureClient`, never the callback time. The device rate is estimated from
device position against QPC over a baseline of at least three seconds; the remaining
phase error is removed by a small change of the resampling ratio (at most 0.2%).
Gaps over 30 ms, lost packets and timestamp resets resynchronize with silence.
Idle loopback is filled with silence half a second behind real time.

Pausing freezes the timeline. A processing stall over five seconds (system sleep)
is treated as a pause.

## Buffer and snapshots

Each track is stored in one-second reference counted blocks from a pool. Blocks that
only ever received silence are not allocated, so memory use is at most 288,000 bytes
per buffered second. A snapshot takes references to finished blocks and copies the
ones still being written, so recording is never interrupted.
