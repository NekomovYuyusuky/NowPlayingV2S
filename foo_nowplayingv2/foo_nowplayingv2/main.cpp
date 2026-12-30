#include "stdafx.h"
#include "main.h"
#include "util.h"
#include <windows.h>

DECLARE_COMPONENT_VERSION("foo_nowplayingv2", "1.6", "plugin for NowPlayingV2S");

namespace
{
	const wchar_t* const kPipeName = L"\\\\.\\pipe\\NowPlayingV2SPIPE";

	// Writes the whole payload to the named pipe, waiting up to 1 second
	// for the server. Runs on a worker thread.
	void send_to_pipe(const std::string& payload)
	{
		if (!WaitNamedPipeW(kPipeName, 1000))
		{
			console::print("[foo_nowplayingv2] could not connect to pipe.");
			return;
		}
		HANDLE pipe = CreateFileW(kPipeName, GENERIC_WRITE, 0, NULL, OPEN_EXISTING, 0, NULL);
		if (pipe == INVALID_HANDLE_VALUE)
		{
			console::print("[foo_nowplayingv2] could not open pipe.");
			return;
		}
		bool failed = false;
		std::size_t sent = 0;
		while (sent < payload.size())
		{
			DWORD written = 0;
			if (!WriteFile(pipe, payload.data() + sent,
				static_cast<DWORD>(payload.size() - sent), &written, NULL) || written == 0)
			{
				failed = true;
				break;
			}
			sent += written;
		}
		CloseHandle(pipe);
		if (failed)
		{
			console::print("[foo_nowplayingv2] failed to write to pipe.");
		}
	}

	std::string meta_value(const file_info_impl& info, const char* key)
	{
		return info.meta_exists(key) ? std::string(info.meta_get(key, 0)) : std::string();
	}
}

void MinatoYukina::on_init()
{
	yukina_ptr.reset(new play_callback_minato_yukina());
#ifdef _DEBUG
	console::print(
		std::string("initialized foo_nowplayingv2 debug build(" + std::string(__DATE__) + " " + std::string(__TIME__) + ")").
		c_str());
#else
	console::print(
		std::string("initialized foo_nowplayingv2 release build(" + std::string(__DATE__) + " " + std::string(__TIME__) + ")").
		c_str());
#endif
}

void MinatoYukina::on_quit()
{
}

void play_callback_minato_yukina::on_playback_new_track(metadb_handle_ptr p_track)
{
	//get playing file info
	std::unique_ptr<file_info_impl> fileInfo(new file_info_impl());
	p_track->get_info(*fileInfo);
	abort_callback_impl abortCallback;
	pfc::list_single_ref_t<metadb_handle_ptr> trackList(p_track);
	pfc::list_single_ref_t<GUID> guidList(album_art_ids::cover_front);
	auto iPtr = static_api_ptr_t<album_art_manager_v3>()->open_v3(trackList, guidList, NULL, abortCallback);
	std::string coverData;
	try
	{
		auto dataPtr = iPtr->query(album_art_ids::cover_front, abortCallback);
#ifdef _DEBUG
		std::stringstream ss;
		ss << dataPtr->get_ptr();
		console::print((std::string("[foo_nowplayingv2] cover address:") + ss.str()).c_str());
		console::print((std::string("[foo_nowplayingv2] cover size:") + std::to_string(dataPtr->get_size())).c_str());
#endif
		coverData.assign(static_cast<const char*>(dataPtr->get_ptr()),
			static_cast<std::size_t>(dataPtr->get_size()));
	}
	catch (exception_album_art_not_found)
	{
#ifdef _DEBUG
		console::print("[foo_nowplayingv2] albumart not found.");
#endif
	}
	std::string json = "{"
		"\"title\":\"" + foo_nowplayingv2::json_escape(meta_value(*fileInfo, "TITLE")) + "\","
		"\"album\":\"" + foo_nowplayingv2::json_escape(meta_value(*fileInfo, "ALBUM")) + "\","
		"\"artist\":\"" + foo_nowplayingv2::json_escape(meta_value(*fileInfo, "ARTIST")) + "\","
		"\"albumartist\":\"" + foo_nowplayingv2::json_escape(meta_value(*fileInfo, "ALBUM ARTIST")) + "\","
		"\"composer\":\"" + foo_nowplayingv2::json_escape(meta_value(*fileInfo, "COMPOSER")) + "\","
		"\"year\":\"" + foo_nowplayingv2::json_escape(meta_value(*fileInfo, "DATE")) + "\","
		"\"albumart\":\"" + foo_nowplayingv2::base64_encode(coverData.data(), coverData.size()) + "\""
		"}";
	//start send thread
	//copy payload into the lambda
	std::thread([json]
	{
		send_to_pipe(json);
	}).detach();
}