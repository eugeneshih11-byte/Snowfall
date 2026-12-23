// Only compiled in the isolated test folder. The import has no provider.
extern "C" __declspec(dllimport) int TestDependency();
extern "C" __declspec(dllexport) int rtcCreatePeerConnection(void*) {
    return TestDependency();
}
