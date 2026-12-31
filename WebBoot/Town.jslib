mergeInto(LibraryManager.library, {
  TownInput: function () { return window.linghuTown.input(); },
  TownRender: function (snapshot, sound) {
    window.linghuTown.render(JSON.parse(UTF8ToString(snapshot)), UTF8ToString(sound));
  }
});
