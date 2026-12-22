mergeInto(LibraryManager.library, {
    UndergridPerformanceFrame: function (frame, gameTime, x, y, speed, halfHeight, fuel, allBodies,
        activeBodies, fixedSteps, boost, parked, sectorRadius, streamMs, stepMs, immediateMs, queueSize, ageFrames, searches, indexedMs, scanMs, misses, examined, candidates, live, visible, ccd, contacts, poolHits, managed, collections, physicsNs, allocBytes, reduced, shapes) {
        if (typeof window.undergridPerformanceFrame === "function") {
            window.undergridPerformanceFrame(frame, gameTime, x, y, speed, halfHeight, fuel, allBodies,
                activeBodies, fixedSteps, boost, parked, sectorRadius, HEAPU8.length,
                streamMs, stepMs, immediateMs, queueSize, ageFrames, searches, indexedMs, scanMs, misses, examined, candidates, live, visible, ccd, contacts, poolHits, managed, collections, physicsNs, allocBytes, reduced, shapes);
        }
    },
    UndergridPerformancePhases: function (frame, interest, regions, selectDeposit, planRegion, generate, pack, unpack, preload, immediateSections, pendingSections, gravity, split, save, restore, gcCollections) {
        if (typeof window.undergridPerformancePhases === "function") {
            window.undergridPerformancePhases(frame, interest, regions, selectDeposit, planRegion, generate, pack, unpack, preload, immediateSections, pendingSections, gravity, split, save, restore, gcCollections);
        }
    }
});
