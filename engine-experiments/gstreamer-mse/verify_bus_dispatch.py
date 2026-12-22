"""Check that a private GStreamer bus can be driven by a Windows host loop."""
import argparse
import ctypes as c
import os
from pathlib import Path
import tempfile
import threading
import time


def main(runtime):
    with tempfile.TemporaryDirectory(prefix="scarfari-bus-check-") as scratch:
        os.environ["PATH"] = str(runtime) + os.pathsep + os.environ["PATH"]
        for key in ("GST_PLUGIN_PATH", "GST_PLUGIN_PATH_1_0", "GST_PLUGIN_SYSTEM_PATH_1_0",
                    "GST_PLUGIN_SCANNER_1_0", "GST_REGISTRY_1_0"):
            os.environ.pop(key, None)
        os.environ["GST_PLUGIN_SYSTEM_PATH"] = str(runtime.parent / "lib" / "gstreamer-1.0")
        os.environ["GST_PLUGIN_SCANNER"] = str(runtime.parent / "libexec/gstreamer-1.0/gst-plugin-scanner.exe")
        os.environ["GST_REGISTRY"] = str(Path(scratch) / "registry.bin")
        with os.add_dll_directory(str(runtime)):
            run(runtime, Path(scratch))


def run(runtime, scratch):
    def load(name):
        return c.CDLL(str(runtime / f"{name}-0.dll"))

    def bind(library, name, result, *args):
        fn = getattr(library, name)
        fn.restype, fn.argtypes = result, args
        return fn

    ptr, boolean = c.c_void_p, c.c_int
    gst, glib, obj = (load(n) for n in ("gstreamer-1.0", "glib-2.0", "gobject-2.0"))
    init = bind(gst, "gst_init_check", boolean, ptr, ptr, ptr)
    parse = bind(gst, "gst_parse_launch", ptr, c.c_char_p, ptr)
    state = bind(gst, "gst_element_set_state", c.c_int, ptr, c.c_int)
    bus_for = bind(gst, "gst_element_get_bus", ptr, ptr)
    watch = bind(gst, "gst_bus_create_watch", ptr, ptr)
    unref = bind(gst, "gst_object_unref", None, ptr)
    ctx_new = bind(glib, "g_main_context_new", ptr)
    iterate = bind(glib, "g_main_context_iteration", boolean, ptr, boolean)
    ctx_unref = bind(glib, "g_main_context_unref", None, ptr)
    set_cb = bind(glib, "g_source_set_callback", None, ptr, ptr, ptr, ptr)
    attach = bind(glib, "g_source_attach", c.c_uint, ptr, ptr)
    destroy = bind(glib, "g_source_destroy", None, ptr)
    unref_source = bind(glib, "g_source_unref", None, ptr)
    connect = bind(obj, "g_signal_connect_data", c.c_ulong, ptr, c.c_char_p, ptr, ptr, ptr, c.c_int)
    disconnect = bind(obj, "g_signal_handler_disconnect", None, ptr, c.c_ulong)
    emitter = c.cast(gst.gst_bus_async_signal_func, ptr)
    callback_type = c.CFUNCTYPE(None, ptr, ptr, ptr)
    owner = threading.get_ident()
    if not init(None, None, None):
        raise RuntimeError("Could not initialize isolated native runtime")
    context = ctx_new()

    def pump(limit=16):
        for _ in range(limit):
            if not iterate(context, False):
                break

    def check(graph, wanted):
        pipeline = parse(graph.encode("utf-8"), None)
        if not pipeline:
            raise RuntimeError("Could not create the synthetic pipeline")
        bus = bus_for(pipeline)
        source = watch(bus)
        if not source:
            unref(bus)
            unref(pipeline)
            raise RuntimeError("Could not create a bus watch")
        events, signal_ids, callbacks = [], [], []
        try:
            for kind in ("eos", "error", "state-changed"):
                def observe(_bus, _message, _data, kind=kind):
                    events.append((kind, threading.get_ident()))
                callback = callback_type(observe)
                callbacks.append(callback)
                handler = connect(bus, ("message::" + kind).encode(), c.cast(callback, ptr), None, None, 0)
                if not handler:
                    raise RuntimeError(f"Could not connect {kind}")
                signal_ids.append(handler)
            set_cb(source, emitter, None, None)
            if not attach(source, context):
                raise RuntimeError("Could not attach private context")
            state(pipeline, 4)
            deadline = time.monotonic() + 3
            while time.monotonic() < deadline:
                pump()
                if wanted in {kind for kind, _ in events}:
                    break
                time.sleep(.008)
            if wanted not in {kind for kind, _ in events} or any(tid != owner for _, tid in events):
                raise RuntimeError(f"Missing or misrouted {wanted}: {events}")
            destroy(source)
            size = len(events)
            state(pipeline, 1)
            pump()
            if len(events) != size:
                raise RuntimeError("A retired watch still received a callback")
            print(f"PASS: {wanted}; {size} callbacks on the host thread; none after detaching")
        finally:
            destroy(source)
            state(pipeline, 1)
            for handler in signal_ids:
                disconnect(bus, handler)
            unref_source(source)
            unref(bus)
            unref(pipeline)

    try:
        check("fakesrc num-buffers=4 ! fakesink", "eos")
        missing = (scratch / "not-a-media-file.mp4").as_posix()
        if '"' in missing:
            raise ValueError("Unsupported scratch path for GStreamer parser")
        check(f'filesrc location="{missing}" ! fakesink', "error")
    finally:
        ctx_unref(context)


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("runtime_bin", type=Path)
    main(cli.parse_args().runtime_bin.resolve())
