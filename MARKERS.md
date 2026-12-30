# A quick summary of how to mark code files in this repository

<!-- WOLFGATE: point Wolfgate contributors at the wg-modules skill instead of Frontier's markers -->
> This is Frontier's convention. Wolfgate uses its own `WOLFGATE` markers and no license headers in `_WG`; see
> `.agents/skills/wg-modules/SKILL.md`.

## CSharp

All C# code contributed after 1 July, 2024 23:00:00 UTC should contain the following header:

```csharp
/*
 * New Frontiers - This file is licensed under AGPLv3
 * Copyright (c) [Year] New Frontiers Contributors
 * See AGPLv3.txt for details.
 */
```

For any changes within MIT licensed(upstream) files, the following marker should be used at the start of the modification

```csharp
/* New Frontiers - [Title of changes] - [Description of changes]
This code is licensed under AGPLv3. See AGPLv3.txt */
yourCodeHere();
// End of modified code
```

## Yaml

All Yaml files contributed after 1 July, 2024 23:00:00 UTC should contain the following header:

```yaml
# New Frontiers - This file is licensed under AGPLv3
# Copyright (c) [Year] New Frontiers Contributors
# See AGPLv3.txt for details.
```

For any changes within MIT licensed(upstream) files, the following marker should be used at the start of the modification

```yaml
# New Frontiers - [Title of changes] - [Description of changes]
# This code is licensed under AGPLv3. See LICENSE
modifiedYaml: "Goes Here"
# End of modified code
```

## Note

Both Space Wizards and Nyanotrasen code is licensed under MIT, and any changes made to their code should be marked as AGPLv3 with the above markers.
