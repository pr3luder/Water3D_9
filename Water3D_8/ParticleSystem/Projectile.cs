#region File Description
//-----------------------------------------------------------------------------
// Projectile.cs
//
// Microsoft XNA Community Game Platform
// Copyright (C) Microsoft Corporation. All rights reserved.
//-----------------------------------------------------------------------------
#endregion

#region Using Statements
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using XNAQ3Lib.Q3BSP;
#endregion

namespace Water3D
{
    /// <summary>
    /// This class demonstrates how to combine several different particle systems
    /// to build up a more sophisticated composite effect. It implements a rocket
    /// projectile, which arcs up into the sky using a ParticleEmitter to leave a
    /// steady stream of trail particles behind it. After a while it explodes,
    /// creating a sudden burst of explosion and smoke particles.
    /// </summary>
    class Projectile : Object3D
    {
        #region Constants

        const float trailParticlesPerSecond = 100;
        const int numExplosionParticles = 10;
        const int numExplosionSmokeParticles = 20;
        const float projectileLifespan = 1.5f;
        const float gravity = 0;
        const float projectileSpeed = 60.0f;

        internal static float MaximumTravelDistance { get { return projectileSpeed * projectileLifespan; } }

        #endregion

        #region Fields

        ParticleSystem explosionParticles;
        ParticleSystem explosionSmokeParticles;
        ParticleSystem projectileTrailParticles;
        ParticleEmitter trailEmitter;

        Vector3 velocity;
        float age;
        bool explode;
        bool flying;
        float frameStartAge;
        Object3D ignoredCollisionTarget;

        #endregion


        /// <summary>
        /// Constructs a new projectile.
        /// </summary>
        public Projectile(SceneContainer scene, Vector3 pos, Matrix rotation, Vector3 scale,    
                            ParticleSystem explosionParticles,
                            ParticleSystem explosionSmokeParticles,
                            ParticleSystem projectileTrailParticles,
                            Vector3 direction) : base(scene, pos, rotation, scale)
        {
            this.explosionParticles = explosionParticles;
            this.explosionSmokeParticles = explosionSmokeParticles;
            this.projectileTrailParticles = projectileTrailParticles;
            this.pos = pos;
            this.age = 0.0f;
            this.explode = false;
            BoundingSphere = new BoundingSphere(pos, Math.Abs(scale.X));
            SetDirection(direction);
            
            // Use the particle emitter helper to output our trail particles.
            trailEmitter = new ParticleEmitter(projectileTrailParticles,
                                               trailParticlesPerSecond, pos);
        }

        internal override bool HasCollisionBounds
        {
            get { return base.HasCollisionBounds && flying; }
        }

        internal override bool CanCollideWith(Object3D other)
        {
            if (ReferenceEquals(other, ignoredCollisionTarget))
                return false;

            return !IntersectsCollisionBounds(other, startOnly: true);
        }

        public void IgnoreCollisionWith(Object3D target)
        {
            ignoredCollisionTarget = target;
        }

        private void SetDirection(Vector3 direction)
        {
            if (direction.LengthSquared() <= float.Epsilon)
                throw new ArgumentException("Projectile direction must not be zero.", nameof(direction));

            direction.Normalize();
            velocity = direction * projectileSpeed;
        }

        public override void Update(GameTime time)
        {
            if (flying)
            {
                if (explode)
                {
                    FinishProjectile();
                }
                else
                {
                    float elapsedTime = (float)time.ElapsedGameTime.TotalSeconds;
                    frameStartAge = age;
                    pos += velocity * elapsedTime;
                    velocity.Y -= elapsedTime * gravity;
                    age += elapsedTime;
                    bs.Center = pos;
                }
            }

            base.Update(time);
        }

        internal Object3D ResolveFlight(GameTime time, IReadOnlyList<Object3D> objects)
        {
            if (!flying)
                return null;

            float elapsed = (float)time.ElapsedGameTime.TotalSeconds;
            float endTime = elapsed > 0.0f ? MathHelper.Clamp((projectileLifespan - frameStartAge) / elapsed, 0.0f, 1.0f) : 1.0f;
            bool finished = age >= projectileLifespan;
            Vector3 end = pos;
            Vector3 impact = Vector3.Lerp(oldPos, end, endTime);
            Object3D hit = null;

            if (scene.Landscape != null &&
                scene.Landscape.TryTraceSphere(oldPos, end, bs.Radius, out Vector3 terrainImpact, out float terrainTime) &&
                terrainTime <= endTime)
            {
                endTime = terrainTime;
                impact = terrainImpact;
                finished = true;
            }

            foreach (Object3D other in objects)
            {
                if (ReferenceEquals(this, other))
                    continue;
                if (other is Level3D level)
                {
                    if (!level.IsLoaded)
                        continue;
                    Q3BSPCollisionData collision = level.Level.TraceSphere(oldPos, end, bs.Radius);
                    float hitTime = collision.startOutside ? collision.ratio : 0.0f;
                    if ((collision.startOutside && collision.ratio >= 1.0f) || hitTime > endTime)
                        continue;
                    endTime = hitTime;
                    impact = collision.startOutside ? collision.collisionPoint : oldPos;
                    hit = level;
                    finished = true;
                }
                else if (other.HasCollisionBounds &&
                    (IsRegisteredAsColliderWith(other) || other.IsRegisteredAsColliderWith(this)) &&
                    CanCollideWith(other) && other.CanCollideWith(this) &&
                    TryGetBlockingCollisionTime(other, out float hitTime) && hitTime <= endTime)
                {
                    endTime = hitTime;
                    impact = Vector3.Lerp(oldPos, end, hitTime);
                    hit = other;
                    finished = true;
                }
            }

            pos = finished ? impact : end;
            bs.Center = pos;
            UpdateCollisionBounds();
            trailEmitter.Update(new GameTime(time.TotalGameTime, TimeSpan.FromSeconds(elapsed * endTime)), pos);
            if (finished)
            {
                explode = true;
                FinishProjectile();
            }
            return hit;
        }

        private void FinishProjectile()
        {
            if (!flying)
                return;

            for (int i = 0; i < numExplosionParticles; i++)
                explosionParticles.AddParticle(pos, velocity);

            for (int i = 0; i < numExplosionSmokeParticles; i++)
                explosionSmokeParticles.AddParticle(pos, velocity);

            flying = false;
        }

        public override void Draw(GameTime gameTime)
        {
            base.Draw(gameTime);
        }

        public override void drawIndexedPrimitives()
        {

        }

        public void reset()
        {
            age = 0.0f;
            explode = false;
        }

        public Vector3 Pos
        {
            get
            {
                return pos;
            }
            set
            {
                pos = value;
                oldPos = value;
                bs.Center = value;
                trailEmitter = new ParticleEmitter(projectileTrailParticles, trailParticlesPerSecond, value);
            }
        }

        public Vector3 Dir
        {
            set
            {
                SetDirection(value);
            }
        }

        public bool Explode
        {
            get
            {
                return explode;
            }
            set
            {
                explode = value;
            }
        }

        public bool Flying
        {
            get
            {
                return flying;
            }
            set
            {
                flying = value;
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
