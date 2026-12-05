mergeInto(LibraryManager.library, {
  WordDefenseReadHands: function(destination) {
    var frame = window.wordDefenseHands;
    if (!frame || performance.now() - frame.time > 350) return 0;
    HEAPF32.set(frame.points, destination >> 2);
    return frame.count;
  }
});
