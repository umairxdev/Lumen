(() => {
  const root = document.documentElement;
  const mast = document.querySelector(".mast");
  const menu = document.querySelector("#toggle-nav");
  const nav = document.querySelector("#nav");
  const reduce = matchMedia("(prefers-reduced-motion: reduce)");
  const small = matchMedia("(max-width: 680px)");
  const expanded = () => menu.getAttribute("aria-expanded") === "true";
  const showMenu = (show) => {
    mast.classList.toggle("expanded", show);
    menu.setAttribute("aria-expanded", String(show));
    if (show) nav.querySelector("a").focus({ preventScroll: true });
  };
  menu.addEventListener("click", () => showMenu(!expanded()));
  document.addEventListener("click", (e) => {
    if (expanded() && !menu.contains(e.target)) showMenu(false);
  });
  document.addEventListener("focusin", (e) => {
    if (expanded() && !menu.contains(e.target) && !nav.contains(e.target)) showMenu(false);
  });
  document.addEventListener("keydown", (e) => {
    if (e.key === "Escape" && expanded()) {
      showMenu(false);
      menu.focus();
    }
  });
  small.addEventListener("change", () => showMenu(false));

  // The mark and illustrations share a single, interruptible entrance.
  const effects = new Set();
  function animate(target, frames, duration, delay = 0, easing = "cubic-bezier(.2,.77,.22,1)") {
    if (!target || reduce.matches || !target.animate) return;
    const animation = target.animate(frames, { duration, delay, easing, fill: "backwards" });
    effects.add(animation);
    animation.onfinish = () => effects.delete(animation);
    return animation;
  }
  let startArt = () => {};
  let opening = root.classList.contains("intro-on");
  function settle() {
    root.classList.remove("intro-on", "in-flight");
    opening = false;
    startArt();
    effects.forEach((a) => a.cancel());
    effects.clear();
  }
  function reveal() {
    if (!opening) return;
    if (!root.classList.contains("intro-on") || reduce.matches || document.hidden) return settle();
    root.classList.add("in-flight");
    // Fallback for browsers that cancel a transition while the page is in the background.
    setTimeout(() => {
      if (opening) settle();
    }, 1300);
    const logo = document.querySelector(".opening svg");
    const start = logo.getBoundingClientRect();
    const end = document.querySelector(".brand img").getBoundingClientRect();
    const tx = end.left + end.width / 2 - start.left - start.width / 2;
    const ty = end.top + end.height / 2 - start.top - start.height / 2;
    const arrival = animate(
      logo,
      [
        { transform: "none" },
        { transform: "translate(" + tx + "px," + ty + "px) scale(" + end.width / start.width + ")" },
      ],
      580,
      315,
      "cubic-bezier(.64,0,.17,1)",
    );
    if (arrival) {
      arrival.effect.updateTiming({ fill: "both" });
      arrival.onfinish = () => {
        effects.delete(arrival);
        root.classList.remove("intro-on", "in-flight");
        opening = false;
        arrival.cancel();
        startArt();
      };
    }
    const rise = (selector, delay, amount, time, scale = 1) =>
      animate(
        document.querySelector(selector),
        [
          { opacity: 0, transform: "translateY(" + amount + "px) scale(" + scale + ")" },
          { opacity: 1, transform: "none" },
        ],
        time,
        delay,
      );
    // Let the traveling mark clear the text column on narrow screens.
    rise(".hero-copy", small.matches ? 702 : 391, small.matches ? 7 : 11, small.matches ? 365 : 475);
    rise(".navigation", 535, 0, 345);
    const objects = Array.from(document.querySelectorAll(".prop .response"));
    for (const [index, prop] of objects.entries()) {
      const offset = index - 3;
      animate(
        prop,
        [
          {
            opacity: 0,
            transform: "translate(" + -offset * 23 + "px,30px) scale(.89) rotate(" + -offset * 5 + "deg)",
          },
          { opacity: 1, transform: "translate(0,-3px) scale(1.01) rotate(0deg)", offset: 0.76 },
          { opacity: 1, transform: "none" },
        ],
        small.matches ? 748 : 830,
        (small.matches ? 605 : 453) + Math.abs(offset) * 54,
        "cubic-bezier(.2,.68,.21,1)",
      );
    }
  }
  if (opening && !reduce.matches && window.scrollY < 10 && !document.hidden) {
    // Let the browser paint the inline mark before asking it to composite the full scene.
    requestAnimationFrame(() => requestAnimationFrame(reveal));
    for (const event of ["pointerdown", "keydown", "touchstart", "wheel", "resize", "pagehide", "scroll"]) {
      window.addEventListener(
        event,
        () => {
          if (opening) settle();
        },
        { passive: true, once: true },
      );
    }
  } else settle();

  // Only transform the artwork. Page content and navigation remain readable at every point.
  const hero = document.querySelector(".hero");
  const primaryDownload = hero.querySelector(".download");
  let frame = 0;
  let cutoff = 0;
  function measure() {
    cutoff = primaryDownload.getBoundingClientRect().bottom + window.scrollY - mast.offsetHeight;
  }
  function paint() {
    frame = 0;
    const y = Math.max(0, scrollY);
    mast.classList.toggle("stuck", y > 12);
    mast.classList.toggle("away", y > cutoff);
  }
  function scroll() {
    if (!frame) frame = requestAnimationFrame(paint);
  }
  window.addEventListener("scroll", scroll, { passive: true });
  function reflow() {
    measure();
    scroll();
  }
  window.addEventListener("resize", reflow, { passive: true });
  if (document.fonts) document.fonts.ready.then(reflow);
  measure();
  paint();
  reduce.addEventListener("change", () => {
    settle();
    scroll();
  });
  if (!("IntersectionObserver" in window) || reduce.matches) return;
  const observer = new IntersectionObserver(
    (entries) => {
      entries.forEach(({ isIntersecting, intersectionRatio, target }) => {
        if (!isIntersecting) return;
        // A sliver of the first illustration can sit under the fold on laptops.
        if (window.scrollY < 10 && intersectionRatio < 0.18) return;
        observer.unobserve(target);
        target.classList.remove("pending");
        animate(
          target,
          [
            { transform: "translateY(22px)", opacity: 0.6 },
            { transform: "none", opacity: 1 },
          ],
          750,
        );
        if (target.classList.contains("puzzle")) {
          for (const [selector, d] of [
            [".plug", -1],
            [".socket", 1],
          ]) {
            animate(
              target.querySelector(selector),
              [{ translate: d * 10 + "% " + d * 3.9 + "%" }, { translate: "0 0" }],
              990,
              45,
              "cubic-bezier(.22,.74,.24,1)",
            );
          }
        }
        const children = target.querySelectorAll("[data-lift]");
        children.forEach((element, i) => {
          const amount = Number(element.dataset.lift) || 20;
          animate(element, [{ translate: "0 " + amount + "px" }, { translate: "0 0" }], 800, 75 * i);
        });
      });
    },
    { threshold: [0, 0.18] },
  );
  const illustrations = document.querySelectorAll("[data-reveal]");
  for (const el of illustrations) el.classList.add("pending");
  startArt = () => {
    for (const el of illustrations) observer.observe(el);
    startArt = () => {};
  };
  if (!opening) startArt();
  else setTimeout(() => startArt(), 1700);
})();

// Only the illustrations track the pointer. Keep text, links and scroll position fixed.
(() => {
  const fine = matchMedia(
    "(any-hover: hover) and (any-pointer: fine) and (prefers-reduced-motion: no-preference)",
  );
  const scenes = [];
  let px = 0,
    py = 0,
    raf = 0,
    last = 0,
    inside = false,
    dirty = false;

  function register(selector, setup) {
    document.querySelectorAll(selector).forEach((area) => {
      const find = (name) => area.querySelector(name);
      scenes.push({ area, update: setup(find, area), x: 0, y: 0, z: 0, tx: 0, ty: 0, tz: 0 });
    });
  }
  // Individual transform properties preserve the angle of the drawing below them.
  function move(el, dx, dy, angle, amount) {
    if (!dx && !dy && !angle && !amount) {
      el.style.removeProperty("translate");
      el.style.removeProperty("rotate");
      el.style.removeProperty("scale");
      return;
    }
    el.style.translate = dx.toFixed(2) + "px " + dy.toFixed(2) + "px";
    el.style.rotate = angle.toFixed(3) + "deg";
    el.style.scale = (1 + amount).toFixed(4);
  }
  function floatingObject(find) {
    const object = find(".response") || find("img");
    return (x, y, z) => {
      object.style.transform =
        !z && !x && !y
          ? ""
          : "perspective(740px) translate3d(" +
            (x * 14).toFixed(2) +
            "px," +
            (y * 9 - z * 15).toFixed(2) +
            "px,0) " +
            "rotateX(" +
            (-y * 17).toFixed(2) +
            "deg) rotateY(" +
            (x * 22).toFixed(2) +
            "deg) " +
            "rotate(" +
            (-x * 7).toFixed(2) +
            "deg) scale(" +
            (1 + z * 0.067).toFixed(3) +
            ")";
    };
  }
  register(".prop, .single-key", floatingObject);
  register(".portfolio", (find) => {
    const lens = find(".glass"),
      front = find(".water"),
      back = find(".snow");
    return (x, y, z) => {
      move(lens, x * 43 + 6 * z, 26 * y - 7 * z, x * 6 + 3 * z, 0.048 * z);
      move(front, -8 * x, -15 * z + 4 * y, -2.8 * z, 0.012 * z);
      move(back, 14 * x, -20 * z + 8 * y, 3.2 * z, 0.019 * z);
    };
  });
  register(".collage", (find) => {
    const ticket = find(".ticket"),
      clip = find(".paperclip"),
      poster = find(".poster");
    const red = find(".red-strip"),
      green = find(".green-strip"),
      memo = find(".memo"),
      tape = find(".tape");
    return (x, y, z) => {
      for (const item of [ticket, clip]) move(item, 9 * x - 4 * z, 6 * y - z * 8, 0, 0);
      move(poster, 12 * x, -14 * z + 7 * y, -2 * z + x * 4, 0.022 * z);
      move(red, 0, 0, -z * 6 + x * 4, 0);
      move(green, 0, 0, z * 5 + x * 4, 0);
      for (const item of [memo, tape]) move(item, -9 * x + 5 * z, -10 * z - 4 * y, 0, 0);
    };
  });
  register(".desk", (find) => {
    const pad = find(".book"),
      pencil = find(".pencil");
    return (x, y, z) => {
      move(pad, x * 9, y * 8 - z * 6, x * 2.7 + 1.1 * z, 0.008 * z);
      move(pencil, x * 19 + 6 * z, y * 15 - z * 10, x * 4 + 3.6 * z, 0.015 * z);
    };
  });
  register(".monitor", (find) => {
    const screen = find(".bezel"),
      photo = find(".studio-art img");
    return (x, y, z) => {
      move(screen, 5 * x, 4 * y - z * 3, 1.5 * x, 0.008 * z);
      move(photo, -11 * x, -8 * y, 0, 0.065 * z);
    };
  });
  register(".instruments", (find) => {
    const ruler = find(".ruler"),
      receipt = find(".receipt"),
      key = find(".braces");
    return (x, y, z) => {
      move(ruler, -10 * x, 5 * y, -3.5 * z, 0);
      move(receipt, x * 10, 7 * y - 8 * z, x * 3 - z * 2, 0.012 * z);
      move(key, 14 * x + 4 * z, 9 * y - 16 * z, x * 6 + 3 * z, 0.042 * z);
    };
  });
  register(".puzzle", (find) => {
    const plug = find(".plug"),
      socket = find(".socket");
    return (x, y, z, width) => {
      const depth = z * width * 0.024;
      move(plug, depth + 9 * x, depth * 0.29 + 9 * y, 0, 0);
      move(socket, -depth + 9 * x, -depth * 0.29 + 9 * y, 0, 0);
    };
  });

  // A wave crosses the illustration once. The canvas sleeps between pointer changes.
  function attachWave(find, art) {
    const calm = matchMedia("(prefers-reduced-motion: reduce)");
    const idle = () => {};
    if (!window.IntersectionObserver) return idle;
    const canvas = find("canvas");
    let render,
      visible = false,
      started = false,
      start = null,
      frame = 0,
      cursor = 0.5,
      pressure = 0;
    function createPainter() {
      const paint = canvas.getContext("2d");
      if (!paint) return idle;
      const width = 1360,
        height = 460;
      function gradient(x1, y1, x2, y2, stops) {
        const grad = brush.createLinearGradient(x1, y1, x2, y2);
        for (const [point, color] of stops) grad.addColorStop(point, color);
        return grad;
      }
      const paper = [249, 248, 244];
      const colors = [
        [110, 166, 198],
        [68, 155, 194],
        [37, 100, 177],
        [83, 153, 197],
        [38, 96, 166],
        [68, 160, 176],
        [52, 133, 117],
        [69, 162, 159],
        [57, 116, 161],
        [104, 162, 199],
      ];
      const peaks = [
        [0.135, 0.053, 60],
        [0.226, 0.029, 37],
        [0.31, 0.058, 94],
        [0.458, 0.075, 146],
        [0.563, 0.05, 65],
        [0.652, 0.08, 137],
        [0.79, 0.048, 53],
        [0.88, 0.032, 17],
      ];
      const peak = (v, w) => Math.exp(-Math.pow(v / w, 2));
      const blend = (a, b, t) => a.map((value, i) => value + (b[i] - value) * t);
      const rgb = (a) => "rgb(" + a.map(Math.round).join(",") + ")";
      const slices = Array.from({ length: 146 }, (_, i) => {
        const t = i / 145,
          c = t * (colors.length - 1),
          j = Math.floor(c);
        const fill = blend(colors[j], colors[Math.min(j + 1, colors.length - 1)], c - j);
        const size = peaks.reduce((sum, [x, w, a]) => sum + a * peak(t - x, w), 8 + 4 * Math.cos(47 * t));
        const r = size * (0.26 + 0.09 * Math.sin(t * 31)) + 9;
        return {
          r,
          x: 57 + 1246 * t,
          wave: Math.sin(t * Math.PI * 7.1) * 0.23,
          t,
          size,
          tilt: 0.27 * 0.71 * Math.cos(t * Math.PI * 6.31 + 0.8) + 0.21 * Math.sin(t * 13 + 0.4),
          fill,
        };
      });

      // Render the shaded ellipses into a single texture, once per visit to this section.
      const sheet = document.createElement("canvas");
      const brush = sheet.getContext("2d");
      if (!brush) return idle;
      const density = 1.65;
      sheet.width = 1536;
      let sx = 0,
        sy = 0,
        row = 0;
      for (const slice of slices) {
        const w = Math.ceil((slice.r * 1.48 + 6) * density),
          h = Math.ceil((slice.size * 2 + 6) * density);
        if (sx + w > sheet.width) {
          sy += row;
          sx = row = 0;
        }
        Object.assign(slice, { sx, sy, w, h });
        sx += w;
        row = Math.max(row, h);
      }
      sheet.height = sy + row;
      brush.lineWidth = 1.57;
      for (const { sx, sy, w, h, r, size, fill } of slices) {
        brush.setTransform(density, 0, 0, density, sx + w / 2, sy + h / 2);
        brush.beginPath();
        brush.ellipse(0, 0, r * 0.74, size, 0, 0, Math.PI * 2);
        brush.fillStyle = gradient(-r, -size, r, size, [
          [0, rgb(blend(fill, paper, 0.52))],
          [0.5, rgb(fill)],
          [1, rgb(blend(fill, [24, 52, 73], 0.3))],
        ]);
        brush.fill();
        brush.fillStyle = gradient(-r, 0, r, 0, [
          [0, "#f6fdfb08"],
          [0.23, "#f6fdfb10"],
          [0.53, "#22497935"],
          [0.79, "#0f38515c"],
          [1, "#10315684"],
        ]);
        brush.fill();
        brush.strokeStyle = gradient(-r, -size, 0, size, [
          [0, "#ffffffcf"],
          [0.5, "#fcffff66"],
          [1, "#ffffff3a"],
        ]);
        brush.stroke();
      }
      let scale = 0;
      return (sweep, hover, intensity) => {
        const factor = Math.max(0.5, Math.min((devicePixelRatio * art.clientWidth) / width, 1.45));
        if (scale !== factor) {
          scale = factor;
          canvas.width = Math.round(width * scale);
          canvas.height = Math.round(height * scale);
          paint.setTransform(scale, 0, 0, scale, 0, 0);
        }
        paint.clearRect(0, 0, width, height);
        for (const { x, wave, t, size, tilt, r, sx, sy, w, h } of slices) {
          const pulse = Math.max(peak(t - sweep, 0.115), intensity * peak(t - hover, 0.085));
          const growth = 1 + 0.18 * pulse - 0.093 * peak(t - sweep - 0.16, 0.12);
          const a = size * growth;
          paint.save();
          paint.translate(x, height * 0.51 + wave * a - 10 * pulse);
          paint.rotate(tilt - 0.09 * pulse);
          const dw = ((w / density) * ((r - 9) * growth + 9)) / r;
          const dh = (h / density) * growth;
          paint.drawImage(sheet, sx, sy, w, h, -dw / 2, -dh / 2, dw, dh);
          paint.restore();
        }
        art.classList.add("animated");
      };
    }
    function stop() {
      cancelAnimationFrame(frame);
      frame = 0;
      start = null;
      pressure = 0;
      art.classList.remove("animated");
    }
    function schedule() {
      if (!frame && visible && !calm.matches) frame = requestAnimationFrame(draw);
    }
    function draw(now) {
      frame = 0;
      if (!visible || calm.matches || document.hidden) return stop();
      if (start !== null && now - start > 1860) start = null;
      if (start === null && pressure < 0.002) return stop();
      render ??= createPainter();
      render(start === null ? 2.5 : ((now - start) / 1860) * 1.7 - 0.35, cursor, pressure);
      if (start !== null) schedule();
    }
    const observer = new IntersectionObserver(
      ([entry]) => {
        visible = entry.isIntersecting;
        if (!visible) {
          stop();
          canvas.width = canvas.height = 1;
          render = null;
        } else if (!calm.matches && !started && entry.intersectionRatio >= 0.4) {
          started = true;
          start = performance.now();
          schedule();
        }
      },
      { threshold: [0, 0.4] },
    );
    observer.observe(art);
    calm.addEventListener("change", stop);
    document.addEventListener("visibilitychange", () => {
      if (document.hidden) stop();
    });
    return (x, y, z) => {
      if (!(visible && !calm.matches)) return;
      pressure = z;
      if (z > 0.001) cursor = Math.max(0, Math.min(1, 0.5 + (0.545 * x) / z));
      schedule();
    };
  }
  register(".resonance", attachWave);
  function target(scene) {
    scene.tx = scene.ty = scene.tz = 0;
    if (!inside) return;
    const rect = scene.area.getBoundingClientRect();
    if (!rect.width || !rect.height || rect.top > innerHeight || rect.bottom < 0) return;
    const x = (2 * (px - rect.left)) / rect.width - 1,
      y = (2 * (py - rect.top)) / rect.height - 1;
    const reach = scene.area.classList.contains("prop") ? 1.8 : 1.7;
    const strength = Math.max(0, 1 - (x * x + y * y) / (reach * reach));
    scene.width = rect.width;
    scene.tz = strength * strength;
    scene.tx = x * scene.tz;
    scene.ty = y * scene.tz;
  }
  function draw(now) {
    raf = 0;
    const dt = last ? Math.min(52, now - last) : 16.7;
    last = now;
    if (dirty) {
      scenes.forEach(target);
      dirty = false;
    }
    let again = false;
    for (const s of scenes) {
      if (s.x === s.tx && s.y === s.ty && s.z === s.tz) continue;
      const mix = 1 - Math.exp(-dt / (s.tz > s.z ? 82 : 130));
      s.x += (s.tx - s.x) * mix;
      s.y += (s.ty - s.y) * mix;
      s.z += (s.tz - s.z) * mix;
      if (Math.abs(s.tx - s.x) + Math.abs(s.ty - s.y) + Math.abs(s.tz - s.z) < 0.001) {
        s.x = s.tx;
        s.y = s.ty;
        s.z = s.tz;
      } else again = true;
      s.update(s.x, s.y, s.z, s.width || 0);
    }
    if (again) raf = requestAnimationFrame(draw);
    else last = 0;
  }
  function queue() {
    dirty = true;
    if (!raf) raf = requestAnimationFrame(draw);
  }
  function release() {
    if (!inside) return;
    inside = false;
    queue();
  }
  window.addEventListener(
    "pointermove",
    (e) => {
      if (!fine.matches || e.pointerType === "touch" || !e.isPrimary) return;
      px = e.clientX;
      py = e.clientY;
      inside = true;
      queue();
    },
    { passive: true },
  );
  window.addEventListener("pointerout", (e) => {
    if (!e.relatedTarget) release();
  });
  for (const type of ["blur", "scroll", "resize", "pointercancel", "pagehide"]) {
    window.addEventListener(type, release, { passive: true });
  }
  fine.addEventListener("change", () => {
    if (fine.matches) return;
    cancelAnimationFrame(raf);
    raf = last = 0;
    inside = dirty = false;
    for (const s of scenes) {
      s.x = s.tx = s.y = s.ty = s.z = s.tz = 0;
      s.update(0, 0, 0, 0);
    }
  });
})();
