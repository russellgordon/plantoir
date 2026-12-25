/* The home page's hero carousel (#840).
 *
 * Without this file the first slide shows alone and the controls stay
 * hidden (style.css). With it: a slide that holds no picture is dropped (its
 * pictures are not taken yet); with two slides or more the Previous and Next
 * buttons show, and the Left and Right arrow keys work while the keyboard is
 * inside the carousel. Nothing moves by itself: there is no timer here, and
 * the change from one slide to the next is not animated.
 */
(function () {
  "use strict";

  function setUp(carousel) {
    var everySlide = carousel.querySelectorAll(".carousel-slide");
    var slides = [];
    for (var i = 0; i < everySlide.length; i++) {
      if (everySlide[i].querySelector("img")) {
        slides.push(everySlide[i]);
      } else {
        everySlide[i].parentNode.removeChild(everySlide[i]);
      }
    }
    if (slides.length < 2) return;

    var controls = carousel.querySelector(".carousel-controls");
    var previous = carousel.querySelector(".carousel-previous");
    var next = carousel.querySelector(".carousel-next");
    var status = carousel.querySelector(".carousel-status");
    var current = 0;

    function show(index, announce) {
      current = (index + slides.length) % slides.length;
      for (var j = 0; j < slides.length; j++) {
        if (j === current) {
          slides[j].classList.add("is-current");
        } else {
          slides[j].classList.remove("is-current");
        }
      }
      var words = slides[current].getAttribute("data-name") + ", " + (current + 1) + " of " + slides.length;
      if (announce) {
        status.textContent = words;
      } else {
        // The first words are put in without being announced: nothing changed.
        status.setAttribute("aria-live", "off");
        status.textContent = words;
        status.setAttribute("aria-live", "polite");
      }
    }

    previous.addEventListener("click", function () { show(current - 1, true); });
    next.addEventListener("click", function () { show(current + 1, true); });
    carousel.addEventListener("keydown", function (event) {
      if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
      if (event.key === "ArrowLeft") {
        show(current - 1, true);
        event.preventDefault();
      } else if (event.key === "ArrowRight") {
        show(current + 1, true);
        event.preventDefault();
      }
    });

    carousel.classList.add("is-ready");
    controls.hidden = false;
    show(0, false);
  }

  var carousels = document.querySelectorAll(".carousel");
  for (var k = 0; k < carousels.length; k++) setUp(carousels[k]);
})();
