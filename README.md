# GameEnginesFinalExamPractical
John Philip Underwood, Student #: 100982375

2026/12/18


# Singleton/Factory:

For Singleton, I made it where on the start it instantiates the spawners, but also reference the UIManager script to update it when points are given from killing enemies, and it was supposed to have it where when enemies are spawned an integer number counts up to keep track of the enemies alive. Every time you killed an enemy it will tick down until it hits zero, where it will "start another wave" by respawning the enemies against except go into each spawner and subtract the fire speed (so they shoot faster) and increase the move speed. 

For Factory I used it for spawning in both enemies and shields. What I did was there is a base class script called Breakable, which upon getting hit by bullets from the player is supposed to be disabled. The shield prefab has that script attached along with the pieces of it that make it up, as the bullets chip away and show damage over time. The enemies have the base Enemy class that inherit from Breakable, which has a completely different behavior where it has points to give and a move speed, and if I had the time the timed delay in shooting back. So, the GameManager collects the references to the ShieldSpawners and EnemySpawners to make them spawn their respective game objects. The EnemySpawners originally were to have it that it assigns the points values based on the id from the Charon Data Editor, but the Game Manager refused to reference the scriptable object holding these values so I had to quickly pivot. 

# Observer/State:
I used Observer for the score UI, where every time an enemy died the points text gets updated to display the current score of the player from the GameManager instance having a public method that calls on the UImanager, as it is the subject that the scoreUI script is observing as the observer. When it gets notified it updates the TextMeshProUGUI text display to reflect the current score. If I had time I would have also included a small counter displaying the current lives of the player as another observer.

For State, it was only used for the player, where there is: idle, move, shoot, and dead. I separated the idle from the move states so that the game doesn't have to countlessly poll the logic for moving via rigidbody2D forces when the player doesn't use the A or D keys. Along with that, the player doesn't move when shooting so the shoot state separates the movement logic from the shooting logic to keep it accurate to the game by briefly pausing while shooting before transitioning back to the idle state. Finally, the dead state is meant to be used when the enemy bullets hit the player, where it's local scale briefly goes to 0 (to make it look like the player is dead), by which after the dealy it goes back to it's regular scale and go back to the idle state. However, there is a bug where apparently every time I shoot the bullet object hits the hitbox of the player causing it to die every time. I tried adding a delay to make it briefly invincible so it doesn't register the bullet but that didn't work. 

# Dirty flag/Object Pooling:
Dirty Flag was used for the UI elements being updated, for both the score and the lives display if I had time. Basically, there is a boolean that checks if the current score is changed, and so when the GameManager calls on the UIManager to update the score it only updates the UI for one frame only and resets in LateUpdate(). This is to prevent any polling for UI updates when it doesn't need too. I would have added similar logic if I managed to touch on the lives counter. It was also used when implementing object pooling to reset the bullets into the object pool. 

Object Pooling was only used for shooting the bullets, where there is a BulletObjectPool script that references the GameObject bullet with the Bullet script attached. As the player shooters only a certain amount of bullets can be instantiated before it recycles them as determined by the dirty flag in the bullet script. 


# Plugin usage (or my attempt of it going horribly wrong): 
When I practiced programming for this exam, I was going to use the Charon Data Editor plugin from the Unity Asset store because I had no idea what kind of plugin I can make, nor have any idea how to make a plugin that is useful. Charon was supposed to help me make a small data table that contained the points for each enemy type from the regular enemies and the special 4th type with the red ufo for bonus points, and in previous attempts using it I thought that I can get away with having it referenced in the GameManager script via scriptable object because that is what happened for me before. When I tried doing it again for this exam it refused to allow me to do so, and I had to pivot hard with the remaining 40 minutes left of programming time. So, I looked through other plugins until I tried settling on the Scriptable Object Editor out of desperation, I thought maybe I can tweak the different scriptable object values with the plugin to mess around with the movement speeds of the enemies for testing in play mode, but even that did not work as when I tried modifying the data fields in editor with the plugin it refused to let me do so. So, it was basically useless. 



# Resources used as I tried to scramble together finishing this:

Some of the scripts I wrote were taken from past Unity projects I made for practice for this upcoming final exam. 

Aseprite (making sprites)

https://discussions.unity.com/t/how-do-i-assign-a-variable-the-proper-sprite-in-the-script-c/210913

https://discussions.unity.com/t/how-to-change-scale-of-a-gameobject-in-run-time/459315

https://stackoverflow.com/questions/22430503/unity-4-3-2d-how-to-assign-programmatically-sprites-to-an-object

https://assetstore.unity.com/packages/tools/utilities/scriptableobject-data-editor-292635#description

https://docs.unity.com/en-us/engine/6000.5/manual/scripting/fundamental-unity-types/class-scriptable-object

https://docs.unity3d.com/6000.2/Documentation/ScriptReference/Rigidbody2D-linearVelocityX.html

https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/scriptableobject

https://assetstore.unity.com/packages/tools/visual-scripting/charon-game-data-editor-95117

https://assetstore.unity.com/packages/tools/utilities/tableforge-scriptableobject-management-tool-326608


