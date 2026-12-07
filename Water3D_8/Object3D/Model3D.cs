/*
 * This file is a part of the work done by Andreas Zimmer for the 
 * University of Trier
 * Systemsoftware and Distributed Systems
 * D-54286 Trier
 * Email: andizimmer@gmx.de
 * You are free to use the code in any way you like, modified, unmodified or copy'n'pasted 
 * into your own work. However, I expect you to respect these points:  
 * - If you use this file and its contents unmodified, or use a major 
     part of this file, please credit the author and leave this note. 
 * - Please don't use it in any commercial manner.   
 * - Share your work and ideas too as much as you can.  
 * - It would be nice, if you sent me your modifications of this project
*/

using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework;

namespace Water3D
{
	/// <summary>
	/// load and draw directx .x - files that
	/// describe a 3D object
	/// </summary>
	public class Model3D : Object3D
	{
        private String modelName;
        private float saveHeight;
        private BoundingSphere bsLocal;
        private readonly Dictionary<ModelMesh, MeshRotation> meshRotations = new Dictionary<ModelMesh, MeshRotation>();
        private BoundingSphere[] manualCollisionSpheres = Array.Empty<BoundingSphere>();
        private ModelMesh manualCollisionMesh;
        private bool useManualCollisionSpheres;
        private float opacity = 1.0f;
        private float fadeDuration;
        private float fadeElapsed;
        private bool fadingOut;

        private sealed class MeshRotation
        {
            public Vector3 Axis;
            public Vector3 Pivot;
            public float RadiansPerSecond;
            public float Angle;
        }

        /// <summary>
        /// Uses one sphere per rigid mesh for object-to-object collision checks and debug drawing.
        /// Manual spheres take precedence when enabled. Terrain and BSP use the combined sphere.
        /// </summary>
        public bool UseMeshCollisionSpheres { get; set; }

        /// <summary>Current visibility of the model, from fully transparent to fully opaque.</summary>
        public float Opacity { get { return opacity; } }

        /// <summary>Starts a fade once. Fully faded models no longer participate in collisions.</summary>
        public void FadeOut(float durationSeconds)
        {
            if (!float.IsFinite(durationSeconds) || durationSeconds <= 0.0f)
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));
            if (fadingOut || opacity <= 0.0f)
                return;
            foreach (ModelMesh mesh in model.Meshes)
                foreach (Effect effect in mesh.Effects)
                    if (!(effect is BasicEffect))
                        throw new InvalidOperationException("FadeOut requires BasicEffect on every mesh.");
            fadeDuration = durationSeconds;
            fadeElapsed = 0.0f;
            fadingOut = true;
        }

        /// <summary>Uses the configured manual spheres for object collisions and debug drawing.</summary>
        public bool UseManualCollisionSpheres
        {
            get { return useManualCollisionSpheres; }
            set
            {
                if (value && manualCollisionSpheres.Length == 0)
                    throw new InvalidOperationException("Configure manual collision spheres before enabling them.");
                useManualCollisionSpheres = value;
            }
        }

        /// <summary>
        /// Configures spheres in the named mesh's local coordinates, before its bone and object transforms.
        /// The spheres follow that mesh's procedural rotation. This does not enable them.
        /// </summary>
        public void SetManualCollisionSpheres(string meshName, params BoundingSphere[] spheres)
        {
            ModelMesh mesh = FindMesh(meshName);
            if (spheres == null)
                throw new ArgumentNullException(nameof(spheres));
            if (spheres.Length == 0)
                throw new ArgumentException("At least one collision sphere is required.", nameof(spheres));
            foreach (BoundingSphere sphere in spheres)
            {
                if (!float.IsFinite(sphere.Center.X) || !float.IsFinite(sphere.Center.Y) ||
                    !float.IsFinite(sphere.Center.Z) || !float.IsFinite(sphere.Radius) || sphere.Radius <= 0.0f)
                    throw new ArgumentException("Collision spheres must have finite centers and positive finite radii.", nameof(spheres));
            }
            manualCollisionMesh = mesh;
            manualCollisionSpheres = (BoundingSphere[])spheres.Clone();
        }

        private ModelMesh FindMesh(string meshName)
        {
            if (string.IsNullOrEmpty(meshName))
                throw new ArgumentException("A mesh name is required.", nameof(meshName));
            ModelMesh selectedMesh = null;
            foreach (ModelMesh mesh in model.Meshes)
            {
                if (mesh.Name == meshName)
                {
                    if (selectedMesh != null)
                        throw new InvalidOperationException("More than one mesh has the name " + meshName + ".");
                    selectedMesh = mesh;
                }
            }
            if (selectedMesh == null)
                throw new ArgumentException("No mesh has the name " + meshName + ".", nameof(meshName));
            return selectedMesh;
        }

        public Model3D(SceneContainer scene, Vector3 pos, Matrix rotation, Vector3 scale, String modelName, bool flipZAxis=false)
            : base(scene, pos, rotation, scale, null, flipZAxis)
		{
			this.scene = scene;
			this.modelName = modelName;
			DisplayName = System.IO.Path.GetFileName(modelName);

			this.saveHeight = pos.Y;
			/* load model */
			model = scene.Game.Content.Load<Model>(modelName);
			boneTransforms = new Matrix[model.Bones.Count];
			model.CopyAbsoluteBoneTransformsTo(boneTransforms);
			setObject(pos.X, pos.Y, pos.Z);
			if (model.Meshes.Count > 0)
			{
				ModelMesh firstMesh = model.Meshes[0];
				bsLocal = firstMesh.BoundingSphere.Transform(boneTransforms[firstMesh.ParentBone.Index]);
				for (int i = 1; i < model.Meshes.Count; i++)
				{
					ModelMesh mesh = model.Meshes[i];
					BoundingSphere meshSphere = mesh.BoundingSphere.Transform(boneTransforms[mesh.ParentBone.Index]);
					bsLocal = BoundingSphere.CreateMerged(bsLocal, meshSphere);
				}
				hasCollisionBounds = true;
			}
			UpdateCollisionBounds();
		}

		/// <summary>
		/// Rotates a named mesh about an axis and pivot in mesh-local coordinates.
		/// The angular speed is in radians per second; configuring a mesh resets its angle.
		/// </summary>
		public void SetMeshRotation(string meshName, Vector3 axis, Vector3 pivot, float radiansPerSecond)
		{
			if (string.IsNullOrEmpty(meshName))
				throw new ArgumentException("A mesh name is required.", nameof(meshName));
			if (!float.IsFinite(axis.X) || !float.IsFinite(axis.Y) || !float.IsFinite(axis.Z) ||
				!float.IsFinite(axis.LengthSquared()) || axis.LengthSquared() <= 0.0f)
				throw new ArgumentException("The rotation axis must be finite and nonzero.", nameof(axis));
			if (!float.IsFinite(pivot.X) || !float.IsFinite(pivot.Y) || !float.IsFinite(pivot.Z))
				throw new ArgumentException("The rotation pivot must be finite.", nameof(pivot));
			if (!float.IsFinite(radiansPerSecond))
				throw new ArgumentOutOfRangeException(nameof(radiansPerSecond));

			ModelMesh selectedMesh = FindMesh(meshName);

			axis.Normalize();
			meshRotations[selectedMesh] = new MeshRotation { Axis = axis, Pivot = pivot, RadiansPerSecond = radiansPerSecond };
			UpdateCollisionBounds();
		}

		/// <summary>Stops a mesh rotation and restores its original orientation.</summary>
		public bool RemoveMeshRotation(string meshName)
		{
			if (string.IsNullOrEmpty(meshName))
				throw new ArgumentException("A mesh name is required.", nameof(meshName));

			foreach (ModelMesh mesh in model.Meshes)
			{
				if (mesh.Name == meshName && meshRotations.Remove(mesh))
				{
					UpdateCollisionBounds();
					return true;
				}
			}
			return false;
		}

		private Matrix GetMeshTransform(ModelMesh mesh)
		{
			Matrix transform = boneTransforms[mesh.ParentBone.Index];
			if (meshRotations.TryGetValue(mesh, out MeshRotation rotation))
			{
				transform = Matrix.CreateTranslation(-rotation.Pivot) *
					Matrix.CreateFromAxisAngle(rotation.Axis, rotation.Angle) *
					Matrix.CreateTranslation(rotation.Pivot) * transform;
			}
			return transform;
		}

		public override void Update(GameTime gameTime)
		{
			if (fadingOut)
			{
				fadeElapsed += (float)gameTime.ElapsedGameTime.TotalSeconds;
				opacity = MathHelper.Clamp(1.0f - fadeElapsed / fadeDuration, 0.0f, 1.0f);
				if (opacity <= 0.0f)
				{
					fadingOut = false;
					hasCollisionBounds = false;
				}
			}
			foreach (MeshRotation rotation in meshRotations.Values)
			{
				double angle = rotation.Angle + rotation.RadiansPerSecond * gameTime.ElapsedGameTime.TotalSeconds;
				rotation.Angle = (float)Math.IEEERemainder(angle, Math.PI * 2.0);
			}
			if (meshRotations.Count > 0)
				UpdateCollisionBounds();
			base.Update(gameTime);
		}

		internal override void UpdateCollisionBounds()
		{
			UpdateWorldMatrix();
			if (hasCollisionBounds)
			{
				BoundingSphere localBounds = bsLocal;
				if (meshRotations.Count > 0)
				{
					ModelMesh firstMesh = model.Meshes[0];
					localBounds = firstMesh.BoundingSphere.Transform(GetMeshTransform(firstMesh));
					for (int i = 1; i < model.Meshes.Count; i++)
					{
						ModelMesh mesh = model.Meshes[i];
						localBounds = BoundingSphere.CreateMerged(localBounds, mesh.BoundingSphere.Transform(GetMeshTransform(mesh)));
					}
				}
				bs = localBounds.Transform(worldMatrix);
			}
		}

		internal override int GetCollisionSphereCount(bool useMeshSpheres)
		{
			if (!HasCollisionBounds)
				return 0;
			if (!useMeshSpheres && useManualCollisionSpheres)
				return manualCollisionSpheres.Length;
			return useMeshSpheres || UseMeshCollisionSpheres ? model.Meshes.Count : 1;
		}

		internal override BoundingSphere GetCollisionSphere(int index, bool useMeshSpheres)
		{
			if (!useMeshSpheres && useManualCollisionSpheres)
			{
				if (!HasCollisionBounds || index < 0 || index >= manualCollisionSpheres.Length)
					throw new ArgumentOutOfRangeException(nameof(index));
				return manualCollisionSpheres[index].Transform(GetMeshTransform(manualCollisionMesh) * worldMatrix);
			}
			if (!useMeshSpheres && !UseMeshCollisionSpheres)
				return base.GetCollisionSphere(index, false);
			if (!HasCollisionBounds || index < 0 || index >= model.Meshes.Count)
				throw new ArgumentOutOfRangeException(nameof(index));

			ModelMesh mesh = model.Meshes[index];
			return mesh.BoundingSphere.Transform(GetMeshTransform(mesh) * worldMatrix);
		}

		public override void DrawDebug()
		{
			if (opacity > 0.0f)
				base.DrawDebug();
		}

		public override void Draw(GameTime time)
		{
			if (opacity <= 0.0f)
				return;
			UpdateWorldMatrix();
			Matrix wm = worldMatrix;
            //worldMatrix = Matrix.CreateFromQuaternion(rotationQuat) * Matrix.CreateTranslation(pos);
            foreach (ModelMesh mesh in model.Meshes)
            {

                worldMatrix = GetMeshTransform(mesh) * wm;

                foreach (Effect currentEffect in mesh.Effects)
                {
                    updateEffects(currentEffect);
                }

                if (opacity < 1.0f)
                {
                    BlendState previousBlend = GraphicsDevice.BlendState;
                    DepthStencilState previousDepth = GraphicsDevice.DepthStencilState;
                    var alphaValues = new Dictionary<BasicEffect, float>();
                    try
                    {
                        foreach (Effect currentEffect in mesh.Effects)
                        {
                            if (!(currentEffect is BasicEffect effect))
                                throw new InvalidOperationException("FadeOut requires BasicEffect on every mesh.");
                            alphaValues.Add(effect, effect.Alpha);
                            effect.Alpha *= opacity;
                        }
                        GraphicsDevice.BlendState = BlendState.AlphaBlend;
                        GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
                        mesh.Draw();
                    }
                    finally
                    {
                        foreach (var entry in alphaValues)
                            entry.Key.Alpha = entry.Value;
                        GraphicsDevice.BlendState = previousBlend;
                        GraphicsDevice.DepthStencilState = previousDepth;
                    }
                }
                else
                    mesh.Draw();

            }
            base.Draw(time);
        }

		public override void drawIndexedPrimitives()
		{
            
		}

        public override void setEffect(EffectContainer effectContainer)
        {
            base.setEffect(effectContainer);
            foreach (ModelMesh mesh in model.Meshes)
            {
                foreach (ModelMeshPart meshPart in mesh.MeshParts)
                {
                    if (effectContainer.getEffect().GetType() != typeof(BasicEffect))
                    {
                        meshPart.Effect = effectContainer.getEffect();
                    }
                    else
                    {
                    }
                }
            }
        }

        public String ModelName
        {
            get
            {
                return modelName;
            }
        }

        public override void initVertexBuffer()
        {
            throw new NotImplementedException();
        }

        public override void initIndexBuffer()
        {
            throw new NotImplementedException();
        }
	}
}
