# V2 building scale audit

## Before the change

Mesh bounds come from the original full-detail, style 0 geometry buffers at level 1, measured along their local axes before world rotation. Lot dimensions include yards. Storey pitches use the main facade walls and exclude roofs and equipment. Industrial halls and facade bands do not necessarily represent occupiable floors. Street has two 3 m lanes and two 1.5 m sidewalks. Avenue and Highway have four 3.25 m and four 3.75 m lanes, respectively.

| Zone | Density | Original lot size (cells) | Lot width x depth (m) | Mesh width x depth x height (m) | Visible storeys | m per storey |
|---|---|---|---|---|---:|---:|
| R | Low | 1 x 1 | 4 x 4 | 3.70 x 3.70 x 1.88 | 2 | ≈0.60 |
| R | Low | 1 x 2 | 4 x 8 | 3.76 x 7.68 x 2.16 | 2 | ≈1.00 |
| R | Low | 2 x 2 | 8 x 8 | 7.52 x 7.52 x 1.98 | 3 | ≈0.66 |
| R | Low | 3 x 3 | 12 x 12 | 11.28 x 11.28 x 2.59 | 4 | ≈0.65 |
| R | Low | 4 x 4 | 16 x 16 | 15.04 x 15.04 x 3.21 | 5 | ≈0.64 |
| R | Medium | 1 x 1 | 4 x 4 | 3.70 x 3.70 x 1.88 | 2 | ≈0.60 |
| R | Medium | 1 x 2 | 4 x 8 | 3.76 x 7.68 x 2.16 | 2 | ≈1.00 |
| R | Medium | 2 x 2 | 8 x 8 | 7.52 x 7.52 x 3.13 | 7 | ≈0.39 |
| R | Medium | 3 x 3 | 12 x 12 | 11.28 x 11.28 x 4.34 | 10 | ≈0.40 |
| R | Medium | 4 x 4 | 16 x 16 | 15.04 x 15.04 x 5.56 | 14 | ≈0.37 |
| R | High | 1 x 1 | 4 x 4 | 3.70 x 3.70 x 1.88 | 2 | ≈0.60 |
| R | High | 1 x 2 | 4 x 8 | 3.76 x 7.68 x 2.16 | 2 | ≈1.00 |
| R | High | 2 x 2 | 8 x 8 | 7.52 x 7.52 x 3.13 | 7 | ≈0.39 |
| R | High | 3 x 3 | 12 x 12 | 11.28 x 11.28 x 4.34 | 10 | ≈0.40 |
| R | High | 4 x 4 | 16 x 16 | 15.04 x 15.04 x 5.56 | 14 | ≈0.37 |
| C | Low | 1 x 1 | 4 x 4 | 3.70 x 3.70 x 1.44 | 2 | ≈0.56 |
| C | Low | 1 x 2 | 4 x 8 | 3.92 x 3.76 x 2.01 | 4 | ≈0.28 |
| C | Low | 2 x 2 | 8 x 8 | 7.52 x 7.52 x 2.91 | 6 | ≈0.33 |
| C | Low | 3 x 3 | 12 x 12 | 11.28 x 11.28 x 3.81 | 8 | ≈0.36 |
| C | Low | 4 x 4 | 16 x 16 | 15.04 x 15.04 x 4.71 | 9 | ≈0.42 |
| C | Medium | 1 x 1 | 4 x 4 | 3.70 x 3.70 x 1.44 | 2 | ≈0.56 |
| C | Medium | 1 x 2 | 4 x 8 | 3.92 x 3.76 x 2.01 | 4 | ≈0.28 |
| C | Medium | 2 x 2 | 8 x 8 | 7.52 x 7.52 x 3.61 | 7 | ≈0.39 |
| C | Medium | 3 x 3 | 12 x 12 | 11.28 x 11.28 x 5.21 | 10 | ≈0.43 |
| C | Medium | 4 x 4 | 16 x 16 | 15.04 x 15.04 x 6.81 | 14 | ≈0.42 |
| C | High | 1 x 1 | 4 x 4 | 3.70 x 3.70 x 1.44 | 2 | ≈0.56 |
| C | High | 1 x 2 | 4 x 8 | 3.92 x 3.76 x 2.01 | 4 | ≈0.39 |
| C | High | 2 x 2 | 8 x 8 | 7.52 x 7.52 x 3.61 | 7 | ≈0.45 |
| C | High | 3 x 3 | 12 x 12 | 11.28 x 11.28 x 5.21 | 10 | ≈0.47 |
| C | High | 4 x 4 | 16 x 16 | 15.04 x 15.04 x 6.81 | 14 | ≈0.45 |
| I | Low | 1 x 1 | 4 x 4 | 3.70 x 3.70 x 1.52 | 1 | ≈1.52 |
| I | Low | 1 x 2 | 4 x 8 | 3.76 x 3.76 x 1.47 | 2 | ≈0.76 |
| I | Low | 2 x 2 | 8 x 8 | 7.52 x 7.52 x 1.91 | 2 | ≈0.99 |
| I | Low | 3 x 3 | 12 x 12 | 11.28 x 11.28 x 2.35 | 2 | ≈1.22 |
| I | Low | 4 x 4 | 16 x 16 | 15.04 x 15.04 x 2.78 | 2 | ≈1.44 |
| I | Medium | 1 x 1 | 4 x 4 | 3.70 x 3.70 x 1.52 | 1 | ≈1.52 |
| I | Medium | 1 x 2 | 4 x 8 | 3.76 x 3.76 x 1.47 | 2 | ≈0.76 |
| I | Medium | 2 x 2 | 8 x 8 | 7.52 x 7.52 x 1.91 | 2 | ≈0.99 |
| I | Medium | 3 x 3 | 12 x 12 | 11.28 x 11.28 x 2.35 | 2 | ≈1.22 |
| I | Medium | 4 x 4 | 16 x 16 | 15.04 x 15.04 x 2.78 | 2 | ≈1.44 |
| I | High | 1 x 1 | 4 x 4 | 3.70 x 3.70 x 1.52 | 1 | ≈1.52 |
| I | High | 1 x 2 | 4 x 8 | 3.76 x 3.76 x 1.47 | 2 | ≈0.76 |
| I | High | 2 x 2 | 8 x 8 | 7.52 x 7.52 x 1.91 | 2 | ≈0.99 |
| I | High | 3 x 3 | 12 x 12 | 11.28 x 11.28 x 2.35 | 2 | ≈1.22 |
| I | High | 4 x 4 | 16 x 16 | 15.04 x 15.04 x 2.78 | 2 | ≈1.44 |

At level 1, the original 1 x 1 renderer picked the low residential and commercial silhouettes even if the saved parcel had a higher planned density. The larger parcel mesh used the planned density.

The commercial multi-cell rows count the upper facade. Add a separate 0.90 m ground floor in low or medium density and a 0.46 m ground floor in high density. The medium- and high-density residential multi-cell rows include a separate 0.38 m podium in the overall height.

| Building or reference | Lot width x depth (m) | Mesh width x depth x height (m) | Visible storeys | m per storey |
|---|---|---|---:|---:|
| Police station | 8 x 8 | 3.78 x 3.78 x 3.82 | 2 | 1.78 |
| Hospital | 8 x 8 | 3.78 x 3.78 x 5.22 | 3 | 1.65 |
| Fire station | 8 x 8 | 3.78 x 3.78 x 3.62 | 2 | 1.68 |
| Preschool | 4 x 4 | 3.92 x 3.96 x 1.98 | 1 | 1.36 |
| Primary school | 8 x 8 | 7.84 x 7.92 x 2.47 | 2 | 1.22 |
| High school | 12 x 8 | 11.76 x 7.92 x 3.60 | 3 | 1.19 |
| University | 16 x 12 | 15.68 x 11.88 x 4.54 | 4 | 1.13 |
| Large water pump | 8 x 8 | 3.70 x 3.70 x 1.30 | 1 | 1.17 |
| Wastewater works | 8 x 8 | 3.70 x 3.70 x 1.30 | 1 | 1.17 |
| Coal plant | 8 x 8 | 3.62 x 3.62 x 4.14 | Industrial hall | N/A |
| Moving sedan | N/A | 2.17 x 4.61 x 2.01 | N/A | N/A |
| Adult pedestrian (base rig) | N/A | ~0.31 x 0.17 x 0.58 | N/A | N/A |
| Street tree | N/A | ~1.2 x 1.2 x 1.4-1.9 | N/A | N/A |
| Street lamp | N/A | 0.45 x 0.24 x 3.76 | N/A | N/A |

Sources are `RoadProfile`, `BuildingManagerV2`, `BuildingRendererV2`, `BuildingStyleCatalog.Meshes`, `BuildingMeshFactory` and its ZoneLots, IndustrialLots and Schools partials, `BuildingCatalog`, `CitizenMeshFactory`, `VehicleSimulationV2`, `TreeMeshFactory`, and `RoadRibbonRenderer`. Street tree and pedestrian bounds are estimates from their source.

The checked-in demo starts with **666 buildings**, **30,812 residents** and **4,732,004 cash**. Its apartments are placed at explicit coordinates, so changes in automatic zoning capacity also need comparison on a separately zoned road.

## Proposed target

| Item | V2 target |
|---|---|
| Residential storey | 3.2 m |
| Office or commercial storey | 3.75 m above a 4.5 m ground floor |
| Industrial hall | 5 m reference clear height |
| Low-rise homes | 8-12 m frontage, 20-32 m lot depth |
| Apartments, offices and large industrial lots | 16-28 m frontage, 20-32 m lot depth |
| Sedan | 4.5 m long, 1.8 m wide |
| Adult pedestrian | About 1.75 m, preserving child and adult proportions |
| Street furniture | Trees about 3-5 m tall and lamps about 5.5 m tall |

Keep 4 m paint cells to preserve save addresses. Group several cells into each new buildable lot. Maintain the existing tick cadence and keep road, rail and shoreline attachment points aligned.
