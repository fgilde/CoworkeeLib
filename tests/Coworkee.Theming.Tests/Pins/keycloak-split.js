var coworkee = {"layout":"split","side":"left","media":"https://app.example/sea.jpg","video":false,"background":null,"backgroundVideo":false,"backgroundDim":0,"fill":true,"fillAnimated":false,"panelAnimated":false,"glass":false,"aurora":false,"logoSize":null,"appName":"Pin \u003CApp\u003E","title":null,"subtitle":null,"notice":null};
(function () {
  var root = document.documentElement;
  root.classList.add("cw-layout-" + coworkee.layout, "cw-side-" + coworkee.side);
  if (coworkee.glass) {
    root.classList.add("cw-surface-glass", "cw-transparent");
  }

  if (coworkee.aurora) {
    root.classList.add("cw-with-aurora", "cw-transparent");
  }

  if (coworkee.logoSize) {
    root.classList.add("cw-logo-" + coworkee.logoSize);
  }

  if (coworkee.layout === "spotlight") {
    root.classList.add("cw-transparent");
  }

  if (coworkee.panelAnimated) {
    root.classList.add("cw-panel-animated");
  }

  if (coworkee.background || coworkee.fill) {
    // behind the whole page, independent of the panel's media: an image, a video or the page fill (--cw-page-fill)
    root.classList.add("cw-has-background");
    if (coworkee.fillAnimated) {
      root.classList.add("cw-fill-animated");
    }

    document.addEventListener("DOMContentLoaded", function () {
      var back = document.createElement("div");
      back.className = "cw-background";
      back.setAttribute("aria-hidden", "true");
      back.style.setProperty("--cw-dim", coworkee.backgroundDim + "%");
      if (coworkee.background && coworkee.backgroundVideo) {
        var clip = document.createElement("video");
        clip.src = coworkee.background;
        clip.muted = clip.loop = clip.playsInline = true;
        clip.autoplay = !matchMedia("(prefers-reduced-motion: reduce)").matches;
        back.appendChild(clip);
      } else if (coworkee.background) {
        back.style.backgroundImage = "url(" + JSON.stringify(coworkee.background) + ")";
      }

      document.body.prepend(back);
    });
  }

  // the administrators' own texts on the sign-in page, in the page's language
  var lang = (document.documentElement.lang || "").toLowerCase();
  var pick = function (texts) {
    return texts ? texts[lang] || texts[lang.split("-")[0]] || texts[""] || null : null;
  };
  if (coworkee.title || coworkee.subtitle || coworkee.notice) {
    document.addEventListener("DOMContentLoaded", function () {
      var heading = document.getElementById("kc-page-title");
      if (!heading || document.body.dataset.pageId !== "login-login") {
        return;
      }

      var title = pick(coworkee.title);
      if (title) {
        heading.textContent = title;
      }

      var after = heading;
      [["subtitle", "cw-subtitle"], ["notice", "cw-notice"]].forEach(function (part) {
        var text = pick(coworkee[part[0]]);
        if (text) {
          var line = document.createElement("p");
          line.className = part[1];
          line.textContent = text;
          after.insertAdjacentElement("afterend", line);
          after = line;
        }
      });
    });
  }

  if (coworkee.aurora) {
    // soft fields of the fill's or the theme's colors above the page background
    document.addEventListener("DOMContentLoaded", function () {
      var aurora = document.createElement("div");
      aurora.className = "cw-aurora";
      aurora.setAttribute("aria-hidden", "true");
      for (var i = 0; i < 3; i++) {
        aurora.appendChild(document.createElement("span"));
      }

      var back = document.querySelector(".cw-background");
      if (back) {
        back.insertAdjacentElement("afterend", aurora);
      } else {
        document.body.prepend(aurora);
      }
    });
  }

  if (coworkee.layout === "spotlight" && coworkee.appName) {
    // the app name in big letters on the open side of the page
    document.addEventListener("DOMContentLoaded", function () {
      var caption = document.createElement("h2");
      caption.className = "cw-caption";
      caption.setAttribute("aria-hidden", "true");
      caption.textContent = coworkee.appName;
      document.body.prepend(caption);
    });
  }

  if (coworkee.layout === "stack") {
    // the cards behind the form show the media and lean the other way for the registration
    document.addEventListener("DOMContentLoaded", function () {
      if (document.body.dataset.pageId === "login-register") {
        root.classList.add("cw-flipped");
      }

      var main = document.querySelector(".pf-v5-c-login__main");
      if (main && coworkee.media && !coworkee.video) {
        main.style.setProperty("--cw-media", "url(" + JSON.stringify(coworkee.media) + ")");
      }
    });
  }

  if (coworkee.layout !== "split" && coworkee.layout !== "slide" && coworkee.layout !== "poster") {
    return;
  }

  document.addEventListener("DOMContentLoaded", function () {
    // the registration shows the panel on the other side, like the app's own sign-in pages
    if (coworkee.layout === "slide" && document.body.dataset.pageId === "login-register") {
      root.classList.replace("cw-side-" + coworkee.side, "cw-side-" + (coworkee.side === "left" ? "right" : "left"));
    }

    var aside = document.createElement("aside");
    aside.className = coworkee.media ? "cw-media cw-has-media" : "cw-media";
    aside.setAttribute("aria-hidden", "true");
    if (coworkee.media && coworkee.video) {
      var video = document.createElement("video");
      video.src = coworkee.media;
      video.autoplay = video.muted = video.loop = video.playsInline = true;
      aside.appendChild(video);
    } else if (coworkee.media) {
      aside.style.backgroundImage = "url(" + JSON.stringify(coworkee.media) + ")";
    }

    if (coworkee.layout !== "split" && coworkee.appName) {
      var name = document.createElement("h2");
      name.textContent = coworkee.appName;
      aside.appendChild(name);
    }

    // the poster's claim: the sign-in title
    var claim = coworkee.layout === "poster" ? pick(coworkee.title) : null;
    if (claim) {
      var line = document.createElement("p");
      line.textContent = claim;
      aside.appendChild(line);
    }

    document.body.prepend(aside);
  });
})();
