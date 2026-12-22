cmake_minimum_required(VERSION 3.25)
option(SCARFARI_CONFIGURE_ONLY "Check SDK layout; do not invoke a C++ compiler" OFF)

if (SCARFARI_CONFIGURE_ONLY)
    project(ScarfariWinGStreamerSDK LANGUAGES NONE)
else ()
    project(ScarfariWinGStreamerSDK LANGUAGES CXX)
    if (NOT WIN32 OR NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
        message(FATAL_ERROR "Use a native Windows x64 C++ compiler")
    endif ()
endif ()

include("${SCARFARI_WEBKIT_SOURCE}/Source/cmake/ScarfariWinGStreamerSDK.cmake")
foreach (_component IN ITEMS GSTREAMER GSTREAMER_APP GSTREAMER_BASE GSTREAMER_ALLOCATORS
        GSTREAMER_PBUTILS GSTREAMER_AUDIO GSTREAMER_TAG GSTREAMER_VIDEO)
    if (NOT EXISTS "${${_component}_LIBRARIES}" OR NOT IS_DIRECTORY "${${_component}_INCLUDE_DIRS}")
        message(FATAL_ERROR "SDK did not export ${_component}")
    endif ()
endforeach ()
if (NOT TARGET ScarfariWinGStreamerGLib)
    message(FATAL_ERROR "SDK did not export the portable GLib target")
endif ()
if (NOT SCARFARI_CONFIGURE_ONLY)
    add_executable(ScarfariWinGStreamerLinkProbe link-probe.cpp)
    target_include_directories(ScarfariWinGStreamerLinkProbe PRIVATE "${GSTREAMER_INCLUDE_DIRS}")
    target_link_libraries(ScarfariWinGStreamerLinkProbe PRIVATE ScarfariWinGStreamerGLib
        "${GSTREAMER_LIBRARIES}" "${GSTREAMER_APP_LIBRARIES}" "${GSTREAMER_BASE_LIBRARIES}"
        "${GSTREAMER_ALLOCATORS_LIBRARIES}" "${GSTREAMER_PBUTILS_LIBRARIES}"
        "${GSTREAMER_AUDIO_LIBRARIES}" "${GSTREAMER_TAG_LIBRARIES}" "${GSTREAMER_VIDEO_LIBRARIES}")
endif ()
