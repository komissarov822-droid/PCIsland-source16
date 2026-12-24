/* PC Island bridge: TeamSpeak 3 (Plugin API 26) -> локальный Named Pipe */
#include <windows.h>
#include <stdio.h>
#include <string.h>
#include "teamspeak/public_definitions.h"
#include "ts3_functions.h"

#define EXPORT __declspec(dllexport)
#define MAX_TALKERS 32

static struct TS3Functions ts3;
static struct { uint64 sch; anyID id; char name[256]; } talkers[MAX_TALKERS];
static int count;
static CRITICAL_SECTION lock;
static HANDLE stopEvent, changedEvent, worker;

static int find(uint64 sch, anyID id) {
    for (int i = 0; i < count; i++) if (talkers[i].sch == sch && talkers[i].id == id) return i;
    return -1;
}

static int nickname(uint64 sch, anyID id, char* out, size_t size) {
    char* value = NULL;
    if (ts3.getClientVariableAsString(sch, id, CLIENT_NICKNAME, &value) != 0 || !value) return 0;
    _snprintf_s(out, size, _TRUNCATE, "%s", value);
    ts3.freeMemory(value);
    for (char* p = out; *p; p++) if (*p == '\t' || *p == '\r' || *p == '\n') *p = ' ';
    return 1;
}

static void removeAt(int i) { talkers[i] = talkers[--count]; SetEvent(changedEvent); }

static void forget(uint64 sch, anyID id) {
    EnterCriticalSection(&lock);
    int i = find(sch, id);
    if (i >= 0) removeAt(i);
    LeaveCriticalSection(&lock);
}

/* Пишет в канал только этот поток, поэтому TeamSpeak не ждёт PC Island */
static DWORD WINAPI pipeThread(LPVOID unused) {
    static char message[MAX_TALKERS * 260];
    HANDLE pipe = INVALID_HANDLE_VALUE;
    OVERLAPPED io = {0};
    io.hEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
    HANDLE wake[2] = { stopEvent, changedEvent };
    while (WaitForMultipleObjects(2, wake, FALSE, 1000) != WAIT_OBJECT_0) {
        if (pipe == INVALID_HANDLE_VALUE)
            pipe = CreateFileW(L"\\\\.\\pipe\\PCIsland.TeamSpeak", GENERIC_WRITE, 0, NULL, OPEN_EXISTING,
                FILE_FLAG_OVERLAPPED | SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION, NULL);
        if (pipe == INVALID_HANDLE_VALUE) continue;
        EnterCriticalSection(&lock);
        size_t n = 0;
        message[n++] = 'S';
        for (int i = 0; i < count; i++) {
            size_t length = strlen(talkers[i].name);
            message[n++] = '\t';
            memcpy(message + n, talkers[i].name, length);
            n += length;
        }
        message[n++] = '\n';
        LeaveCriticalSection(&lock);
        DWORD written = 0;
        ResetEvent(io.hEvent);
        BOOL ok = WriteFile(pipe, message, (DWORD)n, NULL, &io);
        if (!ok && GetLastError() == ERROR_IO_PENDING) {
            HANDLE pending[2] = { stopEvent, io.hEvent };
            if (WaitForMultipleObjects(2, pending, FALSE, 500) != WAIT_OBJECT_0 + 1) CancelIo(pipe);
            ok = TRUE;
        }
        if (!ok || !GetOverlappedResult(pipe, &io, &written, TRUE)) { CloseHandle(pipe); pipe = INVALID_HANDLE_VALUE; }
    }
    if (pipe != INVALID_HANDLE_VALUE) CloseHandle(pipe);
    CloseHandle(io.hEvent);
    return 0;
}

EXPORT const char* ts3plugin_name(void) { return "PC Island"; }
EXPORT const char* ts3plugin_version(void) { return "1.0"; }
EXPORT int ts3plugin_apiVersion(void) { return 26; }
EXPORT const char* ts3plugin_author(void) { return "PC Island"; }
EXPORT const char* ts3plugin_description(void) { return "Shows who is talking in PC Island (local named pipe)."; }
EXPORT void ts3plugin_setFunctionPointers(const struct TS3Functions funcs) { ts3 = funcs; }

EXPORT int ts3plugin_init(void) {
    InitializeCriticalSection(&lock);
    count = 0;
    stopEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
    changedEvent = CreateEventW(NULL, FALSE, FALSE, NULL);
    worker = CreateThread(NULL, 0, pipeThread, NULL, 0, NULL);
    return worker ? 0 : 1;
}

EXPORT void ts3plugin_shutdown(void) {
    SetEvent(stopEvent);
    WaitForSingleObject(worker, INFINITE);
    CloseHandle(worker); CloseHandle(stopEvent); CloseHandle(changedEvent);
    DeleteCriticalSection(&lock);
}

EXPORT void ts3plugin_onTalkStatusChangeEvent(uint64 sch, int status, int whisper, anyID id) {
    char name[256];
    if (status != STATUS_TALKING) { forget(sch, id); return; }
    if (!nickname(sch, id, name, sizeof name)) return;
    EnterCriticalSection(&lock);
    int i = find(sch, id);
    if (i < 0 && count < MAX_TALKERS) i = count++;
    if (i >= 0) { talkers[i].sch = sch; talkers[i].id = id; strcpy_s(talkers[i].name, sizeof talkers[i].name, name); }
    LeaveCriticalSection(&lock);
    SetEvent(changedEvent);
}

EXPORT void ts3plugin_onUpdateClientEvent(uint64 sch, anyID id, anyID invoker, const char* invokerName, const char* invokerUid) {
    char name[256];
    if (!nickname(sch, id, name, sizeof name)) return;
    EnterCriticalSection(&lock);
    int i = find(sch, id);
    if (i >= 0) { strcpy_s(talkers[i].name, sizeof talkers[i].name, name); SetEvent(changedEvent); }
    LeaveCriticalSection(&lock);
}

EXPORT void ts3plugin_onConnectStatusChangeEvent(uint64 sch, int status, unsigned int error) {
    if (status != STATUS_DISCONNECTED) return;
    EnterCriticalSection(&lock);
    for (int i = count - 1; i >= 0; i--) if (talkers[i].sch == sch) removeAt(i);
    LeaveCriticalSection(&lock);
}

/* ушедший из канала может не прислать окончание речи */
EXPORT void ts3plugin_onClientMoveEvent(uint64 sch, anyID id, uint64 from, uint64 to, int vis, const char* msg) { forget(sch, id); }
EXPORT void ts3plugin_onClientMoveTimeoutEvent(uint64 sch, anyID id, uint64 from, uint64 to, int vis, const char* msg) { forget(sch, id); }
EXPORT void ts3plugin_onClientMoveMovedEvent(uint64 sch, anyID id, uint64 from, uint64 to, int vis, anyID by, const char* byName, const char* byUid, const char* msg) { forget(sch, id); }
EXPORT void ts3plugin_onClientKickFromChannelEvent(uint64 sch, anyID id, uint64 from, uint64 to, int vis, anyID by, const char* byName, const char* byUid, const char* msg) { forget(sch, id); }
EXPORT void ts3plugin_onClientKickFromServerEvent(uint64 sch, anyID id, uint64 from, uint64 to, int vis, anyID by, const char* byName, const char* byUid, const char* msg) { forget(sch, id); }
EXPORT void ts3plugin_onClientBanFromServerEvent(uint64 sch, anyID id, uint64 from, uint64 to, int vis, anyID by, const char* byName, const char* byUid, uint64 time, const char* msg) { forget(sch, id); }
