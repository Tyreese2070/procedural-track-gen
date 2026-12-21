# Plan

**Status:** waiting for answers. The plan itself gets written once the questions below are answered.

**How to answer:** write after each **Answer:**. "Default" is fine, and so is "not sure".

## Must answer first

These change what gets built, and are costly to reverse.

### 1. What is the end goal?

- **A.** A track design tool where you can test drive what you make
- **B.** A driving game that happens to have generated tracks

Default: A

**Answer:**

### 2. Browser or game engine?

- **Browser (Three.js):** reuses all the current code, quick to change, opens anywhere. Wheel support and top-end visuals are harder.
- **Unity or Godot:** better for a full game, wheels and visuals. The generator has to be ported first.

Default: browser if question 1 is A, Unity or Godot if it is B

**Answer:**

### 3. How should driving feel?

- **A.** Arcade: easy and forgiving
- **B.** Semi-realistic: grip limits, weight transfer and downforce, but playable on a keyboard
- **C.** Simulation: as realistic as possible, best with a wheel

Default: B

**Answer:**

### 4. What will you drive with?

Keyboard, controller, or wheel and pedals? If a wheel, which one?

Default: keyboard and controller

**Answer:**

### 5. What kind of car?

The lap simulation assumes an F1-like car. A slower car, such as GT3, makes the same track feel very different: more corners need braking and laps take longer.

Default: one F1-like car to start

**Answer:**

## Would help, but not blocking

### 6. Are the layouts good enough?

Try about 20 tracks. List any seeds you like or dislike, with your slider settings if you changed them, and why. Is there a flaw that keeps coming up?

**Answer:**

### 7. How should the first 3D version look?

- **A.** Plain: road, land, kerbs and barriers only, so driving comes sooner
- **B.** Scenery too: trees, grandstands and buildings from the start

Default: A

**Answer:**

### 8. Will this ever be public or sold?

It affects the Spa data, which has licence terms, and whether the GitHub repo stays private.

Default: private for now

**Answer:**

### 9. Anything missing?

Features you want that haven't come up yet, or anything you want dropped.

**Answer:**

---

## Plan

To be written after the answers above.
