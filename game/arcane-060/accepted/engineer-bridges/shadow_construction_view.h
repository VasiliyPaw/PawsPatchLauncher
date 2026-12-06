/* A single loaded scene keeps both render branches. Selection, placement and
 * construction state remain owned by the original actor and its usual view. */
static U bridge_shadow_scene_child(Roads *d, U root, const char *wanted)
{
    U children = P(root, 0xc8);
    U count = P(root, 0xd0);
    U index;
    if (!children || count > 32) return 0;
    for (index = 0; index < count; ++index) {
        U child = P(children, index * 4);
        const char *name;
        const char *target = wanted;
        if (!child || P(child, 0) != d->image + 0x53b88c || P(child, 0x24) != root)
            continue;
        name = (const char *)P(child, 0xc);
        if (!name) continue;
        while (*target && *target == *name) {
            ++target;
            ++name;
        }
        if (!*target && !*name) return child;
    }
    return 0;
}

static void bridge_shadow_construction_view(Roads *d, U view)
{
    U actor = P(view, 0x14);
    U definition = P(view, 0x10);
    U model;
    U root;
    U model_base;
    U deck_base;
    U final;
    U ghost;
    U count;
    U axis;
    unsigned char building;
    union { float opacity; U bits; } fade;
    if (!actor || !definition || P(actor, 0xc) != view || P(actor, 4) != definition)
        return;
    if (!bridge_prefix((W *)P(definition, 8), "paws_bridge_shadow_") ||
        !bridge_kind(definition, &count, &axis))
        return;
    model = P(view, 0x78);
    if (!model || !(P(model, 4) & 2)) return;
    root = P(model, 0xc);
    if (!root || P(root, 0) != d->image + 0x53b88c) return;
    deck_base = bridge_shadow_scene_child(d, root, "BASE");
    if (!deck_base) {
        /* Preprocessing adds its own named base between these nodes. */
        model_base = bridge_shadow_scene_child(d, root, "base");
        if (model_base) deck_base = bridge_shadow_scene_child(d, model_base, "BASE");
    }
    if (!deck_base) return;
    ghost = bridge_shadow_scene_child(d, deck_base, "PawsShadowGhost");
    if (!ghost) return;
    final = bridge_shadow_scene_child(d, deck_base, "Final");
    if (!final) return;

    /* NiAVObject::m_bAppCulled. Neither the simulation nor the root that owns
     * selection and effects is modified. The engine's setter updates its
     * render lists as it changes visibility. Read construction state only. */
    building = (P(actor, 0x100) & 0x200000) != 0 && !(P(actor, 8) & 3);
    if (building) {
        /* Idle or interrupted construction can lose the stock fade event.
         * Keep its model translucent using the same native material setter. */
        if (F(model, 0x48) >= .999f) {
            fade.opacity = .55f;
            m1(d, 0x192676, model, fade.bits);
        }
        m1(d, 0x384cc0, final, 1);
        m1(d, 0x384cc0, ghost, 0);
    } else {
        if (!(B(ghost, 0x20) & 1) && F(model, 0x48) == .55f) {
            fade.opacity = 1.0f;
            m1(d, 0x192676, model, fade.bits);
        }
        m1(d, 0x384cc0, ghost, 1);
        m1(d, 0x384cc0, final, 0);
    }
}
