# Modular Avatar Extensions

> **Disclaimer:** Modular Avatar Extensions (MAEX) is an independent, unofficial package built from scratch. The MAEX project and the Modular Avatar (MA) project are completely separate and unrelated; MAEX is not an official Modular Avatar package and is not affiliated with or endorsed by the Modular Avatar project or its authors.

Editor and build-time extensions for Modular Avatar: transform helpers, reactive objects, constraint wrappers, Phys Bone and Contact
wrappers, avatar/rendering helpers, and an icon generator.

[Documentation](https://t2penbix99wcoxkv3a4g.github.io/VPM-Docs/en-US/modular-avatar-extensions/Overview.html)

## Installation

The package is `io.github.ykysnk.modular-avatar-extensions`, distributed through the repository at
<https://t2penbix99wcoxkv3a4g.github.io/VPM/>. Add that listing to ALCOM or the VPM CLI, then install the package.

It depends on `nadena.dev.modular-avatar`, `io.github.ykysnk.utils` and `io.github.ykysnk.localization`, which VPM installs
with it. Unity 2022.3 or newer. The VRChat SDK is required for the avatar build features and VRChat component conversions.

## What is included

| Category | What it does |
| --- | --- |
| Transform & Hierarchy | Editor helpers and build steps for transforms, names, positions, scale, layer indices and MMD layers |
| Reactive Objects | Param-only, local, friends-only, preview-only, build on/off and editor-only components (and deprecated constraint disabler) |
| Constraints | Parent, position, rotation, scale, aim and look-at constraint wrappers converted to VRChat or Unity constraints |
| Dynamics | Phys Bone, Phys Bone Collider and Contact Sender/Receiver wrappers (and deprecated Root Transform Path components) |
| Avatar & Rendering | Head Chop, Change Material In Build (deprecated, migrates to MA Material Swap) and d4rk Avatar Optimizer Exclude |
| Icon Generator | Icon Generator, Icon Generator Of Reference, Icon Generator Target and shape-key extra data |

Components are added from **Add Component &gt; Modular Avatar EX**. Most are converted to standard VRChat components or applied
during the Modular Avatar build and removed from the built avatar. Layer Index Control is a state machine behaviour for Animator
layer state machines.

## Links to the other packages

| Package | Why |
| --- | --- |
| [`nadena.dev.modular-avatar`](https://github.com/bdunderscore/modular-avatar) | Modular Avatar and the NDMF build pipeline the components extend |
| [`io.github.ykysnk.utils`](https://github.com/T2PeNBiX99wcoxKv3A4g/VPM.Utils) | Shared editor helpers and reflection utilities |
| [`io.github.ykysnk.localization`](https://github.com/T2PeNBiX99wcoxKv3A4g/VPM.Localization) | The editor strings and language selector |

## Documentation

The documentation site covers the installation and each component category:

- [Overview](https://t2penbix99wcoxkv3a4g.github.io/VPM-Docs/en-US/modular-avatar-extensions/Overview.html) - what the package contains
- [Installation](https://t2penbix99wcoxkv3a4g.github.io/VPM-Docs/en-US/modular-avatar-extensions/Installation.html) - the listing,
  dependencies and first steps
- [Transform and Hierarchy](https://t2penbix99wcoxkv3a4g.github.io/VPM-Docs/en-US/modular-avatar-extensions/Transform-and-Hierarchy.html) -
  transform, path, name, scale and Animator layer helpers
- [Reactive Objects](https://t2penbix99wcoxkv3a4g.github.io/VPM-Docs/en-US/modular-avatar-extensions/Reactive-Objects.html) -
  components that toggle objects by parameters or while the avatar is built
- [Constraints](https://t2penbix99wcoxkv3a4g.github.io/VPM-Docs/en-US/modular-avatar-extensions/Constraints.html) - constraint
  wrappers and their conversion
- [Dynamics](https://t2penbix99wcoxkv3a4g.github.io/VPM-Docs/en-US/modular-avatar-extensions/Dynamics.html) - Phys Bone, Contact
  wrappers and deprecated root transform path components
- [Avatar and Rendering](https://t2penbix99wcoxkv3a4g.github.io/VPM-Docs/en-US/modular-avatar-extensions/Avatar-and-Rendering.html) -
  Head Chop, deprecated material changes and optimizer exclusion
- [Icon Generator](https://t2penbix99wcoxkv3a4g.github.io/VPM-Docs/en-US/modular-avatar-extensions/Icons.html) - icon generation
  and extra data

The site is available in English, Japanese, Simplified Chinese and Traditional Chinese; the links above open the English text and
the language picker in the corner switches the rest.

## Credits

- [Modular Avatar](https://github.com/bdunderscore/modular-avatar) - The original.
  ([MIT](https://github.com/bdunderscore/modular-avatar/blob/main/COPYING.md))
- [One Click Inventory](https://github.com/weasel-club/OneClickInventory) - The icon generator path.
  ([MIT](https://github.com/weasel-club/OneClickInventory/blob/main/LICENSE))

## License

MIT, see [LICENSE](LICENSE).
