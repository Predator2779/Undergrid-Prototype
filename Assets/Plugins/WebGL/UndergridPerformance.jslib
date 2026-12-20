mergeInto(LibraryManager.library, {
    UndergridPerformanceFrame: function (frame, gameTime, x, y, speed, halfHeight, fuel, allBodies,
        activeBodies, fixedSteps, boost, parked, sectorRadius) {
        if (typeof window.undergridPerformanceFrame === "function") {
            window.undergridPerformanceFrame(frame, gameTime, x, y, speed, halfHeight, fuel, allBodies,
                activeBodies, fixedSteps, boost, parked, sectorRadius, HEAPU8.length);
        }
    }
});
