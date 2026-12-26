mergeInto(LibraryManager.library, {
  OC_CopyRoomCode: function (ptr) {
    var code = UTF8ToString(ptr);
    var request = { status: 0 };
    Module['ocRoomClipboard'] = request;
    function manual() {
      if (Module['ocRoomClipboard'] !== request) return;
      request.status = -1;
      window.prompt('Copy room code', code);
    }
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(code).then(function () { request.status = 1; }, manual);
      } else {
        manual();
      }
    } catch (e) { manual(); }
  },
  OC_CopyRoomStatus: function () {
    return Module['ocRoomClipboard'].status;
  }
});
