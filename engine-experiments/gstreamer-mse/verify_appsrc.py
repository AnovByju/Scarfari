"""Decode local fMP4 fragments via the app-fed boundary, with no media URLs."""
import argparse
import ctypes as C
import os
from pathlib import Path
import queue
import struct
import tempfile
import threading
import time


class GError(C.Structure):
    _fields_ = [("domain", C.c_uint), ("code", C.c_int), ("message", C.c_char_p)]


def fragmented_mp4(path):
    data = path.read_bytes()
    offset, pending = 0, None
    result = []
    while offset < len(data):
        if offset + 8 > len(data):
            raise ValueError("truncated fixture box")
        size, kind = struct.unpack_from(">I4s", data, offset)
        if size < 8 or offset + size > len(data):
            raise ValueError("unsupported fixture box size")
        end = offset + size
        if kind == b"moof":
            if not result:
                result.append(data[:offset])
            if pending is not None:
                raise ValueError("fragment missing media data")
            pending = offset
        elif kind == b"mdat":
            if pending is None:
                raise ValueError("expected fragmented MP4")
            result.append(data[pending:end])
            pending = None
        offset = end
    if pending is not None or len(result) < 2:
        raise ValueError("fixture missing complete fragments")
    return result


def run(runtime, fixtures, software, registry, *, zero_copy=False, width=1280, height=720, fps=None, min_frames=70):
    plugin_dir = runtime.parent / "lib" / "gstreamer-1.0"
    if not plugin_dir.is_dir() or not (runtime / "gstreamer-1.0-0.dll").is_file():
        raise ValueError("expected the official isolated Windows MSVC runtime bin")
    os.environ["PATH"] = str(runtime) + os.pathsep + os.environ["PATH"]
    for name in ("GST_PLUGIN_PATH", "GST_PLUGIN_PATH_1_0", "GST_PLUGIN_SCANNER_1_0",
                 "GST_PLUGIN_SYSTEM_PATH_1_0", "GST_REGISTRY_1_0"):
        os.environ.pop(name, None)
    os.environ["GST_PLUGIN_SYSTEM_PATH"] = str(plugin_dir)
    os.environ["GST_PLUGIN_SCANNER"] = str(
        runtime.parent / "libexec" / "gstreamer-1.0" / "gst-plugin-scanner.exe")
    os.environ["GST_REGISTRY"] = str(registry)
    os.environ["GST_DEBUG_NO_COLOR"] = "1"
    dll_path = os.add_dll_directory(str(runtime))
    gst = C.CDLL(str(runtime / "gstreamer-1.0-0.dll"))
    app = C.CDLL(str(runtime / "gstapp-1.0-0.dll"))
    glib = C.CDLL(str(runtime / "glib-2.0-0.dll"))
    d3d = C.CDLL(str(runtime / "gstd3d11-1.0-0.dll")) if zero_copy else None
    ptr, u64, size = C.c_void_p, C.c_uint64, C.c_size_t

    def api(lib, name, result, *args):
        fn = getattr(lib, name)
        fn.restype, fn.argtypes = result, args
        return fn

    errptr = C.POINTER(GError)
    init = api(gst, "gst_init_check", C.c_int, ptr, ptr, C.POINTER(errptr))
    parse = api(gst, "gst_parse_launch", ptr, C.c_char_p, C.POINTER(errptr))
    get = api(gst, "gst_bin_get_by_name", ptr, ptr, C.c_char_p)
    state = api(gst, "gst_element_set_state", C.c_int, ptr, C.c_int)
    unref = api(gst, "gst_object_unref", None, ptr)
    mini_unref = api(gst, "gst_mini_object_unref", None, ptr)
    alloc = api(gst, "gst_buffer_new_allocate", ptr, ptr, size, ptr)
    fill = api(gst, "gst_buffer_fill", size, ptr, size, ptr, size)
    caps = api(gst, "gst_sample_get_caps", ptr, ptr)
    sample_buffer = api(gst, "gst_sample_get_buffer", ptr, ptr)
    memory_at = api(gst, "gst_buffer_peek_memory", ptr, ptr, C.c_uint)
    memory_count = api(gst, "gst_buffer_n_memory", C.c_uint, ptr)
    is_texture = api(d3d, "gst_is_d3d11_memory", C.c_int, ptr) if d3d else None
    texture_resource = api(d3d, "gst_d3d11_memory_get_resource_handle", ptr, ptr) if d3d else None
    extract = api(gst, "gst_buffer_extract", size, ptr, size, ptr, size)
    caps_string = api(gst, "gst_caps_to_string", ptr, ptr)
    free = api(glib, "g_free", None, ptr)
    err_free = api(glib, "g_error_free", None, errptr)
    push = api(app, "gst_app_src_push_buffer", C.c_int, ptr, ptr)
    level = api(app, "gst_app_src_get_current_level_bytes", u64, ptr)
    eos = api(app, "gst_app_src_end_of_stream", C.c_int, ptr)
    pull = api(app, "gst_app_sink_try_pull_sample", ptr, ptr, u64)
    sink_eos = api(app, "gst_app_sink_is_eos", C.c_int, ptr)
    get_bus = api(gst, "gst_element_get_bus", ptr, ptr)
    pop = api(gst, "gst_bus_pop_filtered", ptr, ptr, C.c_uint)
    parse_error = api(gst, "gst_message_parse_error", None, ptr, C.POINTER(errptr), ptr)

    def message(err):
        if not err:
            return "no native error detail"
        try:
            return err.contents.message.decode("utf-8", "replace")
        finally:
            err_free(err)

    error = errptr()
    if not init(None, None, C.byref(error)):
        raise RuntimeError(message(error))
    if zero_copy:
        video = "d3d11h264dec ! video/x-raw(memory:D3D11Memory),format=NV12"
    else:
        video = "avdec_h264" if software else "d3d11h264dec ! d3d11download ! video/x-raw,format=NV12"
    prefix = "format=bytes block=true max-bytes=262144 ! qtdemux ! queue max-size-buffers=8"
    suffix = "sync=true max-buffers=6 wait-on-eos=true"
    graph = (
        f"appsrc name=vin {prefix} ! h264parse ! {video} ! appsink name=vout {suffix} "
        f"appsrc name=ain {prefix} ! aacparse ! avdec_aac ! appsink name=aout {suffix}")
    pipe = parse(graph.encode(), C.byref(error))
    if error or not pipe:
        if pipe:
            unref(pipe)
        raise RuntimeError(message(error))
    handles, workers = [], []
    failures = queue.Queue()
    first, video_all = threading.Event(), threading.Event()
    stats = {}
    started = time.monotonic()
    deadline = started + 14
    chunk_limit = 32 * 1024
    try:
        def lookup(name):
            obj = get(pipe, name.encode())
            if not obj:
                raise RuntimeError(f"missing element {name}")
            handles.append(obj)
            return obj

        tracks = [
            ("video", lookup("vin"), lookup("vout"), fragmented_mp4(fixtures / "adaptive-video.mp4")),
            ("audio", lookup("ain"), lookup("aout"), fragmented_mp4(fixtures / "adaptive-audio.mp4")),
        ]
        if len(tracks[0][3]) < 3:
            raise ValueError("video fixture must have at least two fragments")
        bus = get_bus(pipe)
        handles.append(bus)
        if state(pipe, 4) == 0:
            raise RuntimeError("pipeline failed to enter PLAYING")

        def produce(kind, src, fragments):
            peak = 0
            for index, fragment in enumerate(fragments):
                if kind == "video" and index == len(fragments) - 1:
                    if not first.wait(6):
                        raise RuntimeError("no video decoded while the last fragment was withheld")
                    video_all.set()
                for i in range(0, len(fragment), chunk_limit):
                    payload = fragment[i:i + chunk_limit]
                    buffer = alloc(None, len(payload), None)
                    if not buffer:
                        raise MemoryError("GstBuffer allocation")
                    raw = C.create_string_buffer(payload)
                    if fill(buffer, 0, raw, len(payload)) != len(payload):
                        mini_unref(buffer)
                        raise RuntimeError("short GstBuffer copy")
                    # push takes ownership even on failure.
                    result = push(src, buffer)
                    if result != 0:
                        raise RuntimeError(f"{kind} push flow {result}")
                    peak = max(peak, level(src))
            if eos(src) != 0:
                raise RuntimeError(f"{kind} could not signal end of stream")
            if peak > 262144 + chunk_limit:
                raise RuntimeError(f"{kind} appsrc queue exceeded bound: {peak}")
            stats[kind + "_queue_bytes"] = peak

        def consume(kind, sink):
            count, raw_type = 0, ""
            first_at = None
            last_at = None
            while time.monotonic() < deadline:
                sample = pull(sink, 100_000_000)
                if not sample:
                    if sink_eos(sink):
                        break
                    continue
                try:
                    count += 1
                    last_at = time.monotonic()
                    buffer = sample_buffer(sample)
                    if zero_copy and kind == "video":
                        # Validate every output buffer without mapping or downloading it.
                        count_mem = memory_count(buffer)
                        if count_mem == 0:
                            raise RuntimeError("decoder emitted a buffer without texture memory")
                        for i in range(count_mem):
                            memory = memory_at(buffer, i)
                            if not memory or not is_texture(memory) or not texture_resource(memory):
                                raise RuntimeError(f"frame {count} had no native D3D11 texture")
                    if count == 1:
                        first_at = last_at
                        if not (zero_copy and kind == "video"):
                            probe = C.create_string_buffer(64)
                            if extract(buffer, 0, probe, len(probe)) != len(probe):
                                raise RuntimeError(f"{kind} did not deliver CPU-readable samples")
                        textptr = caps_string(caps(sample))
                        try:
                            raw_type = C.string_at(textptr).decode()
                        finally:
                            free(textptr)
                        stats[kind + "_first_ms"] = round((time.monotonic() - started) * 1000)
                        if kind == "video":
                            stats["video_before_last_fragment"] = not video_all.is_set()
                            first.set()
                finally:
                    mini_unref(sample)
            else:
                raise RuntimeError(f"{kind} timed out waiting for EOS")
            stats[kind + "_count"] = count
            if count > 1 and last_at is not None and first_at is not None:
                stats[kind + "_wall_fps"] = round((count - 1) / max(.001, last_at - first_at), 2)
            stats[kind + "_caps"] = raw_type

        def guard(fn, *args):
            try:
                fn(*args)
            except Exception as exc:
                failures.put(str(exc))

        for kind, src, sink, fragments in tracks:
            for target, args in ((consume, (kind, sink)), (produce, (kind, src, fragments))):
                worker = threading.Thread(target=guard, args=(target, *args), daemon=True)
                workers.append(worker)
                worker.start()

        while any(w.is_alive() for w in workers) and time.monotonic() < deadline:
            msg = pop(bus, 2)  # GST_MESSAGE_ERROR
            if msg:
                err = errptr()
                try:
                    parse_error(msg, C.byref(err), None)
                    raise RuntimeError(message(err))
                finally:
                    mini_unref(msg)
            if not failures.empty():
                raise RuntimeError(failures.get())
            time.sleep(.03)

        if any(w.is_alive() for w in workers):
            raise RuntimeError("timed out")
        if not failures.empty():
            raise RuntimeError(failures.get())
        if not all(sink_eos(sink) for _, _, sink, _ in tracks):
            raise RuntimeError("missing end of stream")
        vc, ac = stats["video_caps"], stats["audio_caps"]
        expected_caps = "video/x-raw(memory:D3D11Memory)" if zero_copy else "video/x-raw,"
        if not (stats["video_before_last_fragment"] and stats["video_count"] >= min_frames and
                stats["audio_count"] >= 100 and vc.startswith(expected_caps) and
                f"width=(int){width}" in vc and f"height=(int){height}" in vc and
                (fps is None or f"framerate=(fraction){fps}/1" in vc) and ac.startswith("audio/x-raw")):
            raise RuntimeError(f"unexpected media output: {stats}")
        if fps and stats.get("video_wall_fps", 0) < fps * .95:
            raise RuntimeError(f"decoder test did not sustain requested cadence: {stats}")
        if zero_copy:
            print("Every decoded video buffer carried a D3D11 texture. No CPU read-back in this pipeline.")
        print(f"PASS: {video}; decoded video before the final fragment; both sinks reached EOS")
        for key, value in sorted(stats.items()):
            print(f"{key}={value}")
    finally:
        state(pipe, 1)  # GST_STATE_NULL releases any blocked appsrc calls.
        first.set()
        for worker in workers:
            worker.join(1)
        if not any(w.is_alive() for w in workers):
            for obj in reversed(handles):
                unref(obj)
            unref(pipe)
        dll_path.close()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("runtime_bin", type=Path)
    parser.add_argument("fixtures", type=Path)
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument("--software", action="store_true")
    modes.add_argument("--zero-copy", action="store_true")
    parser.add_argument("--width", type=int, default=1280)
    parser.add_argument("--height", type=int, default=720)
    parser.add_argument("--fps", type=int)
    parser.add_argument("--min-frames", type=int, default=70)
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="scarfari-gst-appsrc-") as scratch:
        run(args.runtime_bin.resolve(), args.fixtures.resolve(), args.software,
            Path(scratch) / "registry.bin", zero_copy=args.zero_copy, width=args.width,
            height=args.height, fps=args.fps, min_frames=args.min_frames)


if __name__ == "__main__":
    main()
