# Scarfari playback and launch checks

The latest UI preview and the native media experiment are separate. No YouTube fix is in either running preview. The alternate WebKit media work requires completing the GStreamer development SDK download and compiling an isolated Windows WebKit build with it. The official Windows SDK download was interrupted at 216,006,656 of 387,559,424 bytes; a subsequent server response was HTTP 503. No verified development package or Windows C++ compiler was available for a full build.

## Public playback

All runs used the pinned Windows WebKit engine in separate signed-out preview processes. No settings, profiles or browser engine were changed.

* Vimeo, Blender's public Big Buck Bunny: playback advanced to 2.45 seconds, had decoded video dimensions and reported no media error by the 10.55-second sample; the document load event completed at 1.54 seconds. The engine did not report meaningful frame counters, so this is not a smoothness or first-decoded-frame claim.
* YouTube, Blender's public 4K watch page: page load event 4.36 seconds. No decoded data, timeline advance or quality menu after the run limit. MediaSource was undefined.
* Public direct MDN MP4: no eligible document sample, so no conclusion about playback; the earlier synthetic local 720p MP4 remains the verified progressive control.

Re-run Vimeo or MDN with --public-video-check and an absolute result path; select Vimeo with SCARFARI_PUBLIC_VIDEO=vimeo. Use --youtube-check for the previous watch page. The checks stop rather than interact with verification or sign-in prompts.

## Page load and direct startup

Three headed loopback runs on this Windows PC with the same fixture. Metrics below are medians; they exclude app launch unless explicitly stated.

| Browser | Uncached fixture | Warm fixture |
| --- | ---: | ---: |
| Scarfari baseline | 312 ms | 57 ms |
| Installed Meridian | 470 ms | 61 ms |

Both requested 12 assets cold and none warm. Isolated Edge attempts did not report from the fixture, so no comparable Edge measurement. These numbers measure local navigation, not internet sites or video startup.

A scratch Scarfari candidate started a command-line HTTP(S) URL without initializing the unused Start Page renderer first. Median launch-to-first-HTTP-request fell from 803 to 556 ms for that fixture, with substantial individual run variation. Warm navigation did not improve in this experiment. The production source now adopts that fast path only for direct HTTP(S) launches, leaving normal blank launch and already open tabs unchanged. The separate Windows --direct-url-check verified that Back still opens Start Page and Forward remains available. No new preview was installed or opened for the timing work.

Vimeo source: https://vimeo.com/1084537
