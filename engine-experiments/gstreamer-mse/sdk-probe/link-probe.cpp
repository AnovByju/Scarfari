#include <gst/gst.h>
#include <gst/app/gstappsrc.h>
#include <gst/video/video.h>

int main()
{
    GError* error = nullptr;
    if (!gst_init_check(nullptr, nullptr, &error)) {
        if (error)
            g_error_free(error);
        return 1;
    }
    GstVideoInfo decoded;
    gst_video_info_init(&decoded);
    GMainContext* host = g_main_context_new();
    g_main_context_unref(host);
    GstElement* source = gst_element_factory_make("appsrc", nullptr);
    if (!source)
        return 2;
    gst_app_src_set_stream_type(GST_APP_SRC(source), GST_APP_STREAM_TYPE_STREAM);
    gst_object_unref(source);
    return 0;
}
